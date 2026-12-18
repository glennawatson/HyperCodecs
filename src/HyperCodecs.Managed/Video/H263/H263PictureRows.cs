// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Reconstructs H.263 I and P pictures one macroblock at a time.</summary>
internal static class H263PictureRows
{
    /// <summary>Reads all the picture's macroblocks and checks its boundary.</summary>
    /// <param name="bits">The reader after the picture header.</param>
    /// <param name="header">The picture mode, geometry and starting quantizer.</param>
    /// <param name="destination">The picture to reconstruct.</param>
    /// <param name="reference">The preceding picture for a predicted picture, otherwise null.</param>
    /// <param name="history">The reusable Annex I workspace, or null when disabled.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    internal static void Read(
        scoped ref MostSignificantBitReader bits,
        in H263PictureHeader header,
        VideoFrame destination,
        VideoFrame? reference,
        H263IntraHistory? history,
        CancellationToken cancellationToken)
    {
        Span<byte> quantizers = header.Motion.UsesDeblockingFilter ? stackalloc byte[H263Format.MaximumMacroblocks] : [];
        var format = header.Format;
        var map = new H263DeblockingMap(quantizers[..(header.Motion.UsesDeblockingFilter ? format.Columns * format.Rows : 0)], format.Columns);
        var picture = new H263PictureReconstruction(header, destination, reference, history);
        if (header.Options.SliceMode != H263SliceMode.None)
        {
            H263SlicePictures.Read(ref bits, picture, map, cancellationToken);
        }
        else if (header.IsPredictive && header.Motion.AllowsFourVectors)
        {
            ReadAdvanced(ref bits, picture, map, cancellationToken);
        }
        else
        {
            ReadRaster(ref bits, picture, map, cancellationToken);
        }

        H263DeblockingFilter.Apply(destination, map, header.Options.UsesModifiedQuantization, cancellationToken);
    }

    /// <summary>Reconstructs the current macroblock using the appropriate intra coefficient syntax.</summary>
    /// <param name="bits">The reader at the transform data.</param>
    /// <param name="destination">The picture receiving reconstructed samples.</param>
    /// <param name="position">The macroblock position.</param>
    /// <param name="macroblock">The decoded block patterns and prediction.</param>
    /// <param name="quantizer">The running luma quantizer.</param>
    /// <param name="options">The current picture coding modes.</param>
    /// <param name="history">The reusable Annex I coefficient prediction history.</param>
    /// <exception cref="InvalidOperationException">The picture uses Annex I intra prediction but no history was given.</exception>
    internal static void ReadResidual(
        scoped ref MostSignificantBitReader bits,
        VideoFrame destination,
        H263MacroblockPosition position,
        H263Macroblock macroblock,
        int quantizer,
        in H263ExtendedOptions options,
        H263IntraHistory? history)
    {
        if (macroblock.IntraPrediction != H263IntraPrediction.Disabled)
        {
            var intraHistory = history ?? throw new InvalidOperationException("Annex I intra prediction needs the coefficient history.");
            H263AdvancedIntraBlocks.Read(ref bits, destination, position, macroblock, quantizer, options.UsesModifiedQuantization, intraHistory);
            return;
        }

        H263ResidualBlocks.Read(ref bits, destination, position, macroblock, quantizer, options);
    }

    /// <summary>Reads a picture with at most one vector per macroblock in raster order.</summary>
    /// <param name="bits">The picture reader after its header.</param>
    /// <param name="picture">The coding options and reconstruction surfaces.</param>
    /// <param name="map">The optional deblocking quantizers.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    /// <exception cref="InvalidDataException">The picture is truncated, or an H.263 picture has unrelated bits after it.</exception>
    private static void ReadRaster(scoped ref MostSignificantBitReader bits, in H263PictureReconstruction picture, scoped H263DeblockingMap map, CancellationToken cancellationToken)
    {
        var header = picture.Header;
        var columns = header.Format.Columns;

        // Only Sorenson Spark pictures can be wider than H.263's 2048 samples; they borrow their vector row instead of using the stack.
        var rented = columns > H263Format.MaximumColumns ? ArrayPool<H263MotionVector>.Shared.Rent(columns) : null;
        try
        {
            var above = rented is null ? stackalloc H263MotionVector[H263Format.MaximumColumns] : rented.AsSpan();
            ReadRasterRows(ref bits, picture, above[..columns], map, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<H263MotionVector>.Shared.Return(rented);
            }
        }

        VerifyEnd(ref bits, header, cancellationToken);
    }

    /// <summary>Checks what follows the last macroblock.</summary>
    /// <param name="bits">The packet reader after the last macroblock.</param>
    /// <param name="header">The picture header.</param>
    /// <param name="cancellationToken">Cancels while reading terminal stuffing.</param>
    /// <exception cref="InvalidDataException">The picture is truncated, or an H.263 picture has unrelated bits after it.</exception>
    private static void VerifyEnd(scoped ref MostSignificantBitReader bits, in H263PictureHeader header, CancellationToken cancellationToken)
    {
        // Flash Video packets often carry padding after the last macroblock, and the SWF specification does not restrict it.
        // Every codeword checks for a truncated packet as it is read, so nothing is left to check for a Sorenson Spark picture.
        if (header.Options.SorensonVersion == H263SorensonVersion.None)
        {
            H263PictureHeader.VerifyEnd(ref bits, header.IsPredictive, cancellationToken);
        }
    }

    /// <summary>Reads every macroblock row of a picture with at most one vector per macroblock.</summary>
    /// <param name="bits">The picture reader after its header.</param>
    /// <param name="picture">The coding options and reconstruction surfaces.</param>
    /// <param name="above">The previous row's vectors, one per column.</param>
    /// <param name="map">The optional deblocking quantizers.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    private static void ReadRasterRows(
        scoped ref MostSignificantBitReader bits,
        in H263PictureReconstruction picture,
        scoped Span<H263MotionVector> above,
        scoped H263DeblockingMap map,
        CancellationToken cancellationToken)
    {
        var header = picture.Header;
        var quantizer = header.Quantizer;
        picture.History?.StartPicture(above.Length);
        for (var row = 0; row < header.Format.Rows; row++)
        {
            var group = row % header.Format.RowsPerGroup == 0 ? row / header.Format.RowsPerGroup : 0;
            var rowHeader = new RowHeader(row, group, header.Motion, header.Options, picture.History);
            ReadRow(ref bits, picture, above, rowHeader, ref quantizer, map, cancellationToken);
        }
    }

    /// <summary>Reads a picture with Annex F, Annex J or Sorenson Spark four-vector rules in raster order.</summary>
    /// <param name="bits">The picture reader after its header.</param>
    /// <param name="picture">The coding options and reconstruction surfaces.</param>
    /// <param name="map">The optional deblocking quantizers.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    /// <exception cref="InvalidDataException">The picture is truncated, or an H.263 picture has unrelated bits after it.</exception>
    private static void ReadAdvanced(scoped ref MostSignificantBitReader bits, in H263PictureReconstruction picture, scoped H263DeblockingMap map, CancellationToken cancellationToken)
    {
        var header = picture.Header;
        var columns = header.Format.Columns;

        // Only Sorenson Spark pictures can be wider than H.263's 2048 samples; they borrow their motion row instead of using the stack.
        var rented = columns > H263Format.MaximumColumns ? ArrayPool<H263MotionFieldEntry>.Shared.Rent(columns) : null;
        try
        {
            var above = rented is null ? stackalloc H263MotionFieldEntry[H263Format.MaximumColumns] : rented.AsSpan();
            Span<int> coefficients = header.Motion.UsesAdvancedPrediction ? stackalloc int[H263ResidualBlocks.DeferredStorage] : [];
            var workspace = new AdvancedRowWorkspace(above[..columns], coefficients, map);
            var quantizer = header.Quantizer;
            picture.History?.StartPicture(columns);
            for (var row = 0; row < header.Format.Rows; row++)
            {
                ReadAdvancedRow(ref bits, row, picture, ref quantizer, workspace, cancellationToken);
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<H263MotionFieldEntry>.Shared.Return(rented);
            }
        }

        VerifyEnd(ref bits, header, cancellationToken);
    }

    /// <summary>Decodes one row with Annex F or J vector rules and retains its vectors.</summary>
    /// <param name="bits">The picture reader at the row start.</param>
    /// <param name="rowNumber">The macroblock row number.</param>
    /// <param name="picture">The coding options and reconstruction surfaces.</param>
    /// <param name="quantizer">The running quantizer.</param>
    /// <param name="workspace">The previous motion row, optional deferred residual, and quantizer map.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    private static void ReadAdvancedRow(
        scoped ref MostSignificantBitReader bits,
        int rowNumber,
        in H263PictureReconstruction picture,
        ref int quantizer,
        scoped AdvancedRowWorkspace workspace,
        CancellationToken cancellationToken)
    {
        var header = picture.Header;
        var group = rowNumber % header.Format.RowsPerGroup == 0 ? rowNumber / header.Format.RowsPerGroup : 0;
        var row = new RowHeader(rowNumber, group, header.Motion, header.Options, picture.History);
        var resetAbove = rowNumber == 0;
        row.History?.StartRow();
        H263AdvancedMacroblock? pending = null;
        H263MotionFieldEntry? left = null;
        var above = workspace.Above;
        for (var column = 0; column < above.Length; column++)
        {
            var macroblock = ReadMacroblock(ref bits, true, row, group, ref quantizer, ref resetAbove, cancellationToken);
            group = 0;

            // An explicit GOB boundary resets differential predictors, not the Annex F overlap.
            H263MotionFieldEntry? upper = rowNumber == 0 ? null : above[column];
            var neighbours = new H263DifferentialNeighbours(left.GetValueOrDefault().Vectors, resetAbove ? null : above[column].Vectors, GetUpperRight(above, column, resetAbove));
            var vectors = H263AdvancedMotionCodes.Read(ref bits, macroblock, neighbours, row.Motion);
            var motion = new H263MotionFieldEntry(vectors, macroblock.IsIntra);
            var current = new H263AdvancedMacroblock(new(column, rowNumber), macroblock, quantizer, motion, new(left?.ForOverlap, upper?.ForOverlap, null));
            H263AdvancedMacroblockDecoder.Read(ref bits, picture, current, ref pending, workspace.Coefficients);
            workspace.Map.Set(current.Position, quantizer, !macroblock.IsSkipped);
            above[column] = motion;
            left = motion;
        }

        H263AdvancedMacroblockDecoder.Flush(picture, null, ref pending, workspace.Coefficients);
    }

    /// <summary>Finds the differential upper-right candidate, honoring the order of section 6.1.1's edge rules.</summary>
    /// <param name="above">The previous row's motion field.</param>
    /// <param name="column">The current macroblock column.</param>
    /// <param name="resetAbove">Whether the upper candidate must be substituted with the left vector.</param>
    /// <returns>Zero at the right picture edge, null at other reset boundaries, or the actual neighbour.</returns>
    private static H263LumaMotion? GetUpperRight(ReadOnlySpan<H263MotionFieldEntry> above, int column, bool resetAbove)
    {
        var upperRight = column + 1;
        if (upperRight == above.Length)
        {
            return default(H263LumaMotion);
        }

        return resetAbove ? null : above[upperRight].Vectors;
    }

    /// <summary>Reconstructs a row and replaces its preceding-row vectors with the new values.</summary>
    /// <param name="bits">The reader at the start of the row.</param>
    /// <param name="picture">The current picture and its reference.</param>
    /// <param name="above">The previous row's vectors.</param>
    /// <param name="row">The macroblock row and its possible group marker.</param>
    /// <param name="quantizer">The current quantizer, carried forward to the next row.</param>
    /// <param name="map">The optional deblocking quantizers.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    private static void ReadRow(
        scoped ref MostSignificantBitReader bits,
        in H263PictureReconstruction picture,
        scoped Span<H263MotionVector> above,
        in RowHeader row,
        ref int quantizer,
        scoped H263DeblockingMap map,
        CancellationToken cancellationToken)
    {
        var group = row.Group;
        var reference = picture.Reference;
        var resetAbove = row.Number == 0;
        row.History?.StartRow();
        H263MotionVector left = default;
        for (var column = 0; column < above.Length; column++)
        {
            var position = new H263MacroblockPosition(column, row.Number);
            var macroblock = ReadMacroblock(ref bits, reference is not null, row, group, ref quantizer, ref resetAbove, cancellationToken);
            group = 0;
            var vector = macroblock.IsIntra || macroblock.IsSkipped
                ? default
                : H263Motion.ReadVector(ref bits, above, left, resetAbove, column, row.Motion);
            if (!macroblock.IsIntra && reference is not null)
            {
                row.History?.SkipMacroblock(column);
                H263Motion.Predict(reference, picture.Destination, position, vector, row.Motion);
            }

            if (!macroblock.IsSkipped)
            {
                ReadResidual(ref bits, picture.Destination, position, macroblock, quantizer, row.Options, row.History);
            }

            map.Set(position, quantizer, !macroblock.IsSkipped);
            above[column] = vector;
            left = vector;
        }
    }

    /// <summary>Consumes group and stuffing headers before reading a real macroblock.</summary>
    /// <param name="bits">The reader before optional headers or the macroblock.</param>
    /// <param name="predictive">Whether the picture uses predictive macroblock syntax.</param>
    /// <param name="row">The coding options and coefficient history.</param>
    /// <param name="group">The expected group number when a header is permitted, otherwise zero.</param>
    /// <param name="quantizer">The quantizer carried through the group and macroblock.</param>
    /// <param name="resetAbove">Whether the preceding row must not supply vector predictions.</param>
    /// <param name="cancellationToken">Cancels reading after any stuffing codeword.</param>
    /// <returns>The decoded macroblock headers.</returns>
    private static H263Macroblock ReadMacroblock(
        scoped ref MostSignificantBitReader bits,
        bool predictive,
        in RowHeader row,
        int group,
        ref int quantizer,
        ref bool resetAbove,
        CancellationToken cancellationToken)
    {
        H263Macroblock macroblock;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (group != 0 && H263GroupHeader.TryRead(ref bits, group, ref quantizer))
            {
                row.History?.StartGroup();
                resetAbove = true;
                group = 0;
            }

            macroblock = H263Macroblock.Read(ref bits, predictive, row.Options, ref quantizer);
        }
        while (macroblock.Mode == H263MacroblockMode.Stuffing);

        return macroblock;
    }

    /// <summary>The beginning of a macroblock row.</summary>
    /// <param name="Number">The zero-based row number.</param>
    /// <param name="Group">The expected group number when a group header is permitted, otherwise zero.</param>
    /// <param name="Motion">The picture's motion vector and interpolation rules.</param>
    /// <param name="Options">The picture's coefficient coding modes.</param>
    /// <param name="History">The prediction history, or null without Annex I.</param>
    private readonly record struct RowHeader(int Number, int Group, H263PictureMotion Motion, H263ExtendedOptions Options, H263IntraHistory? History);

    /// <summary>The scratch storage shared by the rows of a four-vector picture.</summary>
    /// <param name="above">The preceding row's motion field.</param>
    /// <param name="coefficients">The deferred residual storage used by Annex F.</param>
    /// <param name="map">The deblocking quantizers used by Annex J.</param>
    private readonly ref struct AdvancedRowWorkspace(Span<H263MotionFieldEntry> above, Span<int> coefficients, H263DeblockingMap map)
    {
        /// <summary>Gets the motion field overwritten from left to right.</summary>
        internal Span<H263MotionFieldEntry> Above { get; } = above;

        /// <summary>Gets the deferred inter residual storage.</summary>
        internal Span<int> Coefficients { get; } = coefficients;

        /// <summary>Gets the optional deblocking quantizers.</summary>
        internal H263DeblockingMap Map { get; } = map;
    }
}
