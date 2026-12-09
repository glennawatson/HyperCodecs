// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Selects vectors and writes residuals for pictures that allow four-vector macroblocks.</summary>
internal static class H263AdvancedPictureWriter
{
    /// <summary>Writes a predicted picture's macroblocks in raster or slice scan order.</summary>
    /// <param name="writer">The writer after the picture header.</param>
    /// <param name="picture">The picture being encoded and its reference.</param>
    /// <param name="factors">The forward transform weights.</param>
    /// <param name="quantizers">The requested quantizers and optional deblocking map.</param>
    /// <param name="destination">Receives the completed bytes.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    internal static void Write(
        scoped ref MostSignificantBitWriter writer,
        in H263PictureToEncode picture,
        scoped ReadOnlySpan<float> factors,
        scoped H263WriteQuantizers quantizers,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var format = picture.Format.Geometry;
        Span<H263MotionFieldEntry> above = stackalloc H263MotionFieldEntry[H263Format.MaximumColumns];
        Span<H263MotionFieldEntry> row = stackalloc H263MotionFieldEntry[H263Format.MaximumColumns];
        var workspace = new RowWorkspace(above[..format.Columns], row[..format.Columns], factors, quantizers, destination);
        if (picture.Coding.SliceMode == H263SliceMode.None)
        {
            var region = new H263SliceRegion(0, 0, picture.Quantizer);
            WriteSegment(ref writer, picture, new(region, format.Columns * format.Rows), workspace, cancellationToken);
            return;
        }

        var layout = H263SliceLayout.Create(format, picture.Coding.Slices);
        var sliceCount = layout.Count;
        for (var index = 0; index < sliceCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tile = layout.At(index, picture.Quantizer);
            H263SliceHeaders.Write(ref writer, format, tile.Region, index == 0, picture.Coding.SliceFrameIdentifier);
            WriteSegment(ref writer, picture, tile, workspace, cancellationToken);
        }
    }

    /// <summary>Plans and writes the rows in one picture segment in transmission order.</summary>
    /// <param name="writer">The writer immediately before the segment's macroblocks.</param>
    /// <param name="picture">The source and reconstructed reference.</param>
    /// <param name="tile">The segment's start, shape and size.</param>
    /// <param name="workspace">The reusable motion rows, coefficients and output.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    private static void WriteSegment(
        scoped ref MostSignificantBitWriter writer,
        in H263PictureToEncode picture,
        in H263SliceTile tile,
        scoped RowWorkspace workspace,
        CancellationToken cancellationToken)
    {
        var scan = H263SliceScan.Create(tile.Region, workspace.Above.Length);
        var position = scan.Start;
        var quantizer = tile.Region.Quantizer;
        var remaining = tile.MacroblockCount;
        while (remaining != 0)
        {
            var count = Math.Min(scan.ColumnLimit - position.Column, remaining);
            var segmentRow = new RowSegment(scan, position, position.Column + count);
            SearchRow(picture, workspace, segmentRow, cancellationToken);
            quantizer = WriteRow(ref writer, picture, workspace, segmentRow, quantizer, cancellationToken);
            workspace.Row.Slice(position.Column, count).CopyTo(workspace.Above[position.Column..]);
            position = new(scan.LeftColumn, position.Row + 1);
            remaining -= count;
        }
    }

    /// <summary>Chooses the vectors in a row before any block uses its neighbour on the right.</summary>
    /// <param name="picture">The input and reconstructed reference.</param>
    /// <param name="workspace">The previous and current motion rows.</param>
    /// <param name="row">The row's available neighbours and borders.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    private static void SearchRow(in H263PictureToEncode picture, scoped RowWorkspace workspace, in RowSegment row, CancellationToken cancellationToken)
    {
        H263LumaMotion left = default;
        for (var column = row.Start.Column; column < row.ColumnLimit; column++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var position = new H263MacroblockPosition(column, row.Start.Row);
            var differential = row.Scan.GetDifferentialNeighbours(workspace.Above, left, position);
            left = H263AdvancedMotionCodes.Search(picture, position, differential);
            workspace.Row[column] = new(left, false);
        }
    }

    /// <summary>Blends the chosen predictions and writes each block's residual against that result.</summary>
    /// <param name="writer">The writer at the macroblock row.</param>
    /// <param name="picture">The source, reference and destination of the prediction.</param>
    /// <param name="workspace">The planned motion, per-block quantizers, and output.</param>
    /// <param name="row">The row's borders and predictor rules.</param>
    /// <param name="quantizer">The current quantizer at the start of the row.</param>
    /// <param name="cancellationToken">Cancels between macroblocks.</param>
    /// <returns>The quantizer in effect after the row.</returns>
    private static int WriteRow(
        scoped ref MostSignificantBitWriter writer,
        in H263PictureToEncode picture,
        scoped RowWorkspace workspace,
        in RowSegment row,
        int quantizer,
        CancellationToken cancellationToken)
    {
        H263LumaMotion? left = null;
        for (var column = row.Start.Column; column < row.ColumnLimit; column++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var position = new H263MacroblockPosition(column, row.Start.Row);
            var vectors = workspace.Row[column].Vectors;
            var right = column + 1;
            var neighbours = new H263MotionNeighbours(left, row.Scan.GetAbove(workspace.Above, position)?.Vectors, right == row.ColumnLimit ? null : workspace.Row[right].Vectors);
            var differential = row.Scan.GetDifferentialNeighbours(workspace.Above, left.GetValueOrDefault(), position);
            var address = (position.Row * workspace.Above.Length) + column;
            var nextQuantizer = workspace.Quantizers.At(address, quantizer);
            var quantization = new H263MacroblockQuantization(quantizer, nextQuantizer, picture.Coding.UsesModifiedQuantization);
            var prediction = CreatePrediction(picture, position, vectors, differential, quantization);
            Predict(picture, position, vectors, neighbours, prediction.FourVectorCoding.HasValue);
            var isCoded = H263InterMacroblock.Write(ref writer, prediction, workspace.Factors);
            workspace.Quantizers.Deblocking.Set(position, nextQuantizer, isCoded);
            H263PictureWriter.FlushChunk(ref writer, workspace.Destination);
            quantizer = nextQuantizer;
            left = vectors;
        }

        return quantizer;
    }

    /// <summary>Reconstructs the selected prediction with or without Annex F blending.</summary>
    /// <param name="picture">The pictures and motion options.</param>
    /// <param name="position">The macroblock being predicted.</param>
    /// <param name="vectors">The selected luma displacements.</param>
    /// <param name="neighbours">The adjacent displacements for overlapped prediction.</param>
    /// <param name="fourVectors">Whether the macroblock transmits separate block vectors.</param>
    private static void Predict(in H263PictureToEncode picture, H263MacroblockPosition position, in H263LumaMotion vectors, in H263MotionNeighbours neighbours, bool fourVectors)
    {
        var motion = picture.Coding.Motion;
        if (motion.UsesAdvancedPrediction)
        {
            H263AdvancedPrediction.Predict(picture.RequiredReference, picture.RequiredReconstruction, position, vectors, neighbours, motion);
            return;
        }

        H263AdvancedPrediction.PredictUnblended(picture.RequiredReference, picture.RequiredReconstruction, position, vectors, fourVectors, motion);
    }

    /// <summary>Packages the displacement and predictors for inter macroblock syntax.</summary>
    /// <param name="picture">The source, target and vector mode.</param>
    /// <param name="position">The macroblock to encode.</param>
    /// <param name="vectors">The selected luma vectors.</param>
    /// <param name="differential">The available differential predictors.</param>
    /// <param name="quantization">The current and previous luma quantizers.</param>
    /// <returns>The inter macroblock input.</returns>
    private static H263MacroblockPrediction CreatePrediction(
        in H263PictureToEncode picture,
        H263MacroblockPosition position,
        in H263LumaMotion vectors,
        in H263DifferentialNeighbours differential,
        H263MacroblockQuantization quantization)
    {
        var predictor = H263AdvancedMotionCodes.PredictTopLeft(differential);
        var fourVectors = picture.Coding.UsesBlockVectors
            && (picture.Coding.Motion.UsesAdvancedPrediction || vectors != H263LumaMotion.FromSingle(vectors.TopLeft));
        return new(picture.Source, picture.RequiredReconstruction, position, vectors.TopLeft, predictor, quantization, picture.Coding.Motion.UsesExtendedVectors)
        {
            UsesAlternativeInterCodes = picture.Coding.UsesAlternativeInterCodes,
            FourVectorCoding = fourVectors ? new(vectors, H263AdvancedMotionCodes.PredictAll(vectors, differential)) : null,
        };
    }

    /// <summary>The portion of a row covered by a picture segment.</summary>
    /// <param name="Scan">The segment's traversal and predictor bounds.</param>
    /// <param name="Start">The first macroblock in the row.</param>
    /// <param name="ColumnLimit">The exclusive end of the row within this segment.</param>
    private readonly record struct RowSegment(H263SliceScan Scan, H263MacroblockPosition Start, int ColumnLimit);

    /// <summary>The storage shared by all rows of a predicted picture.</summary>
    /// <param name="above">The previously planned row.</param>
    /// <param name="row">The planned vectors of the current row.</param>
    /// <param name="factors">The forward transform weights.</param>
    /// <param name="quantizers">The requested luma quantizers and any recorded deblocking data.</param>
    /// <param name="destination">Receives the completed bytes.</param>
    private readonly ref struct RowWorkspace(
        Span<H263MotionFieldEntry> above,
        Span<H263MotionFieldEntry> row,
        ReadOnlySpan<float> factors,
        H263WriteQuantizers quantizers,
        IBufferWriter<byte> destination)
    {
        /// <summary>Gets the preceding row's motion vectors.</summary>
        internal Span<H263MotionFieldEntry> Above { get; } = above;

        /// <summary>Gets the current row's motion vectors.</summary>
        internal Span<H263MotionFieldEntry> Row { get; } = row;

        /// <summary>Gets the weights for the inter forward transform.</summary>
        internal ReadOnlySpan<float> Factors { get; } = factors;

        /// <summary>Gets the requested and recorded quantizers.</summary>
        internal H263WriteQuantizers Quantizers { get; } = quantizers;

        /// <summary>Gets the picture's output buffer.</summary>
        internal IBufferWriter<byte> Destination { get; } = destination;
    }
}
