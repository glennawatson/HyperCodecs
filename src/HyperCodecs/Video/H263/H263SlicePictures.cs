// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Reconstructs Annex K slices without reusing predictors across their boundaries.</summary>
internal static class H263SlicePictures
{
    /// <summary>The number of macroblock coverage flags held in one word.</summary>
    private const int CoverageWordBits = sizeof(uint) * 8;

    /// <summary>The storage needed to mark each macroblock in the largest picture.</summary>
    private const int MaximumCoverageWords = (H263Format.MaximumMacroblocks + CoverageWordBits - 1) / CoverageWordBits;

    /// <summary>Reads slices in bitstream order and verifies that they cover the picture exactly once.</summary>
    /// <param name="bits">The picture reader before the abbreviated slice header.</param>
    /// <param name="picture">The coding modes, destination and prediction state.</param>
    /// <param name="map">The optional deblocking quantizers in picture order.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    internal static void Read(scoped ref MostSignificantBitReader bits, in H263PictureReconstruction picture, scoped H263DeblockingMap map, CancellationToken cancellationToken)
    {
        var format = picture.Header.Format;
        var total = format.Columns * format.Rows;
        Span<uint> visited = stackalloc uint[MaximumCoverageWords];
        visited = visited[..((total + CoverageWordBits - 1) / CoverageWordBits)];
        visited.Clear();
        var coverage = new SliceCoverage(visited, map);
        Span<H263MotionVector> above = stackalloc H263MotionVector[H263Format.MaximumColumns];
        above = above[..format.Columns];
        var allowsFourVectors = picture.Header.IsPredictive && picture.Header.Motion.AllowsFourVectors;
        Span<H263MotionFieldEntry> advancedAbove = allowsFourVectors ? stackalloc H263MotionFieldEntry[H263Format.MaximumColumns] : [];
        Span<int> coefficients = picture.Header.Motion.UsesAdvancedPrediction ? stackalloc int[H263ResidualBlocks.DeferredStorage] : [];
        picture.History?.StartPicture(format.Columns);
        var mode = picture.Header.Options.SliceMode;
        var slice = H263SliceHeaders.Read(ref bits, format, mode, picture.Header.Quantizer, first: true);
        var previousIdentifier = -1;
        var remaining = total;
        while (true)
        {
            remaining -= allowsFourVectors
                ? ReadAdvancedSlice(ref bits, slice, picture, new(coverage, advancedAbove[..format.Columns], coefficients), remaining, cancellationToken)
                : ReadSlice(ref bits, slice, picture, coverage, above, remaining, cancellationToken);
            if (remaining == 0)
            {
                break;
            }

            var next = H263SliceHeaders.Read(ref bits, format, mode, picture.Header.Quantizer, first: false);
            ValidateTransition(slice, next, mode, previousIdentifier);
            previousIdentifier = next.FrameIdentifier;
            slice = next;
        }

        H263PictureHeader.VerifyEnd(ref bits, picture.Header.IsPredictive, cancellationToken);
    }

    /// <summary>Decodes one slice with Annex F or J motion predictors kept inside its boundaries.</summary>
    /// <param name="bits">The picture reader after the slice header.</param>
    /// <param name="slice">The starting position, width, and quantizer of the current slice.</param>
    /// <param name="picture">The coding options and reconstruction surfaces.</param>
    /// <param name="workspace">The shared coverage, preceding vectors and deferred residual buffers.</param>
    /// <param name="remaining">The number of macroblocks not covered by previous slices.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    /// <returns>The number of macroblocks supplied by the slice.</returns>
    private static int ReadAdvancedSlice(
        scoped ref MostSignificantBitReader bits,
        H263SliceRegion slice,
        in H263PictureReconstruction picture,
        scoped AdvancedWorkspace workspace,
        int remaining,
        CancellationToken cancellationToken)
    {
        var scan = H263SliceScan.Create(slice, workspace.Above.Length);
        var quantizer = slice.Quantizer;
        var history = picture.History;
        history?.StartSlice(scan.LeftColumn, scan.ColumnLimit - scan.LeftColumn);
        history?.StartRow();
        var position = scan.Start;
        H263AdvancedMacroblock? pending = null;
        H263MotionFieldEntry? left = null;
        var count = 0;
        while (count < remaining && !H263SliceHeaders.HasNext(ref bits))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var macroblock = H263Macroblock.Read(ref bits, true, picture.Header.Options, ref quantizer);
            if (macroblock.Mode == H263MacroblockMode.Stuffing)
            {
                continue;
            }

            MarkCovered(workspace.Coverage.Visited, position, picture.Header.Format);
            workspace.Coverage.Map.Set(position, quantizer, !macroblock.IsSkipped);
            var differential = scan.GetDifferentialNeighbours(workspace.Above, left.GetValueOrDefault().Vectors, position);
            var vectors = H263AdvancedMotionCodes.Read(ref bits, macroblock, differential, picture.Header.Motion);
            var motion = new H263MotionFieldEntry(vectors, macroblock.IsIntra);
            var upper = scan.GetAbove(workspace.Above, position);
            var current = new H263AdvancedMacroblock(position, macroblock, quantizer, motion, new(left?.ForOverlap, upper?.ForOverlap, null));
            H263AdvancedMacroblockDecoder.Read(ref bits, picture, current, ref pending, workspace.Coefficients);
            workspace.Above[position.Column] = motion;
            left = motion;
            position = scan.Next(position);
            if (position.Column == scan.LeftColumn)
            {
                H263AdvancedMacroblockDecoder.Flush(picture, null, ref pending, workspace.Coefficients);
                history?.StartRow();
                left = null;
            }

            count++;
        }

        H263AdvancedMacroblockDecoder.Flush(picture, null, ref pending, workspace.Coefficients);
        VerifyShape(slice, scan, position, count);
        return count;
    }

    /// <summary>Reads one complete slice and returns the number of macroblocks it supplied.</summary>
    /// <param name="bits">The reader after the slice header.</param>
    /// <param name="slice">The current slice's position, width and initial quantizer.</param>
    /// <param name="picture">The picture parameters and surfaces.</param>
    /// <param name="coverage">The previous macroblock coverage and optional quantizer map.</param>
    /// <param name="above">The reusable row of motion vectors.</param>
    /// <param name="remaining">The number of macroblocks still needed to complete the picture.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    /// <returns>The number of reconstructed macroblocks in the slice.</returns>
    /// <exception cref="InvalidDataException">The slice overlaps another, is empty, or does not fit the picture.</exception>
    private static int ReadSlice(
        scoped ref MostSignificantBitReader bits,
        H263SliceRegion slice,
        in H263PictureReconstruction picture,
        scoped SliceCoverage coverage,
        scoped Span<H263MotionVector> above,
        int remaining,
        CancellationToken cancellationToken)
    {
        var scan = H263SliceScan.Create(slice, above.Length);
        var position = scan.Start;
        var quantizer = slice.Quantizer;
        var options = picture.Header.Options;
        var history = picture.History;
        history?.StartSlice(scan.LeftColumn, scan.ColumnLimit - scan.LeftColumn);
        history?.StartRow();
        H263MotionVector left = default;
        var count = 0;
        while (count < remaining && !H263SliceHeaders.HasNext(ref bits))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var macroblock = H263Macroblock.Read(ref bits, picture.Header.IsPredictive, options, ref quantizer);
            if (macroblock.Mode == H263MacroblockMode.Stuffing)
            {
                continue;
            }

            MarkCovered(coverage.Visited, position, picture.Header.Format);
            coverage.Map.Set(position, quantizer, !macroblock.IsSkipped);
            var predictor = macroblock.IsIntra || macroblock.IsSkipped ? default : scan.Predict(above, left, position);
            left = ReadMacroblock(ref bits, picture, position, macroblock, predictor, quantizer);
            above[position.Column] = left;
            position = scan.Next(position);
            if (position.Column == scan.LeftColumn)
            {
                history?.StartRow();
                left = default;
            }

            count++;
        }

        VerifyShape(slice, scan, position, count);
        return count;
    }

    /// <summary>Predicts and reconstructs one macroblock and returns its motion vector for its neighbours.</summary>
    /// <param name="bits">The reader at the vector or residual data.</param>
    /// <param name="picture">The picture parameters and surfaces.</param>
    /// <param name="position">The macroblock being decoded.</param>
    /// <param name="macroblock">The coded block flags and macroblock type.</param>
    /// <param name="predictor">The median of the in-slice motion candidates.</param>
    /// <param name="quantizer">The luma quantizer for this macroblock.</param>
    /// <returns>The stored motion vector, or zero for an intra or skipped block.</returns>
    private static H263MotionVector ReadMacroblock(
        scoped ref MostSignificantBitReader bits,
        in H263PictureReconstruction picture,
        H263MacroblockPosition position,
        H263Macroblock macroblock,
        H263MotionVector predictor,
        int quantizer)
    {
        H263MotionVector vector = default;
        if (!macroblock.IsIntra && picture.Reference is { } reference)
        {
            picture.History?.SkipMacroblock(position.Column);
            vector = macroblock.IsSkipped ? default : H263Motion.ReadVector(ref bits, predictor, picture.Header.Motion);
            H263Motion.Predict(reference, picture.Destination, position, vector, picture.Header.Motion);
        }

        if (!macroblock.IsSkipped)
        {
            H263PictureRows.ReadResidual(ref bits, picture.Destination, position, macroblock, quantizer, picture.Header.Options, picture.History);
        }

        return vector;
    }

    /// <summary>Marks a macroblock and rejects out-of-picture or repeated coverage.</summary>
    /// <param name="visited">The bits for the previously read macroblocks.</param>
    /// <param name="position">The position being marked.</param>
    /// <param name="format">The picture dimensions.</param>
    /// <exception cref="InvalidDataException">The macroblock falls outside the picture or overlaps a slice.</exception>
    private static void MarkCovered(Span<uint> visited, H263MacroblockPosition position, H263Format format)
    {
        if (position.Row >= format.Rows)
        {
            throw new InvalidDataException("An H.263 slice extends below its picture.");
        }

        var address = (position.Row * format.Columns) + position.Column;
        ref var word = ref visited[address / CoverageWordBits];
        var mask = 1U << (address % CoverageWordBits);
        if ((word & mask) != 0)
        {
            throw new InvalidDataException("Two H.263 slices cover the same macroblock.");
        }

        word |= mask;
    }

    /// <summary>Rejects empty slices and rectangular slices that end in the middle of a rectangle row.</summary>
    /// <param name="slice">The declared slice region.</param>
    /// <param name="scan">The traversal used for the macroblocks.</param>
    /// <param name="next">The position after the last coded macroblock.</param>
    /// <param name="count">The number of macroblocks in the slice.</param>
    /// <exception cref="InvalidDataException">The slice is empty or incomplete.</exception>
    private static void VerifyShape(H263SliceRegion slice, H263SliceScan scan, H263MacroblockPosition next, int count)
    {
        if (count == 0 || (slice.Columns != 0 && next.Column != scan.LeftColumn))
        {
            throw new InvalidDataException("An H.263 slice is empty or has an incomplete rectangular row.");
        }
    }

    /// <summary>Checks sequential ordering and the frame identifier shared by full slice headers.</summary>
    /// <param name="previous">The preceding slice.</param>
    /// <param name="next">The following slice.</param>
    /// <param name="mode">The slice ordering rules.</param>
    /// <param name="previousIdentifier">The established frame identifier, or -1 for the abbreviated header.</param>
    /// <exception cref="InvalidDataException">The next slice is out of order or carries a different frame identifier.</exception>
    private static void ValidateTransition(H263SliceRegion previous, H263SliceRegion next, H263SliceMode mode, int previousIdentifier)
    {
        if (((mode & H263SliceMode.ArbitraryOrder) == 0 && next.FirstAddress <= previous.FirstAddress)
            || (previousIdentifier >= 0 && next.FrameIdentifier != previousIdentifier))
        {
            throw new InvalidDataException("An H.263 slice has an inconsistent address or frame identifier.");
        }
    }

    /// <summary>The scratch buffers shared across the advanced prediction slices of a picture.</summary>
    /// <param name="coverage">The coverage flags and deblocking quantizers.</param>
    /// <param name="above">The preceding row's motion field.</param>
    /// <param name="coefficients">The coefficients of one macroblock waiting for right-hand motion.</param>
    private readonly ref struct AdvancedWorkspace(SliceCoverage coverage, Span<H263MotionFieldEntry> above, Span<int> coefficients)
    {
        /// <summary>Gets the macroblock coverage and optional deblocking quantizers.</summary>
        internal SliceCoverage Coverage { get; } = coverage;

        /// <summary>Gets the preceding row's motion field.</summary>
        internal Span<H263MotionFieldEntry> Above { get; } = above;

        /// <summary>Gets the coefficient buffer for the macroblock waiting for right-hand motion.</summary>
        internal Span<int> Coefficients { get; } = coefficients;
    }

    /// <summary>The coverage and deblocking data written while visiting a picture's slices.</summary>
    /// <param name="visited">One bit per previously covered macroblock.</param>
    /// <param name="map">The optional deblocking quantizers.</param>
    private readonly ref struct SliceCoverage(Span<uint> visited, H263DeblockingMap map)
    {
        /// <summary>Gets one bit per previously covered macroblock.</summary>
        internal Span<uint> Visited { get; } = visited;

        /// <summary>Gets the quantizers used by the optional edge filter.</summary>
        internal H263DeblockingMap Map { get; } = map;
    }
}
