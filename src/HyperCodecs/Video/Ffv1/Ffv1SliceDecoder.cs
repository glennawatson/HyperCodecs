// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Reconstructs the planar YCbCr slice payloads defined by RFC 9043 §§3 and 4.7.</summary>
internal static class Ffv1SliceDecoder
{
    /// <summary>Decodes the selected area of the picture.</summary>
    /// <param name="reader">The slice's range reader after its header.</param>
    /// <param name="configuration">The shared pixel layout and quantizers.</param>
    /// <param name="header">The slice region and models.</param>
    /// <param name="context">The adaptive probabilities for this slice.</param>
    /// <param name="frame">The picture to fill.</param>
    /// <param name="picture">The shared decoder workspace.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Read(
        ref Ffv1RangeReader reader,
        Ffv1DecodingConfiguration configuration,
        Ffv1SliceHeader header,
        Ffv1SliceContext context,
        VideoFrame frame,
        Ffv1PictureState picture,
        CancellationToken cancellationToken)
    {
        if (configuration.Rice)
        {
            ReadRice(ref reader, configuration, header, context, frame, picture, cancellationToken);
            return;
        }

        var luma = Project(header.Region, configuration.Grid, frame.Width, frame.Height);
        var lumaSet = configuration.Quantizers[header.LumaSet];
        var lumaModels = picture.Prepare(context, lumaSet, chroma: false);
        ReadRangePlane(ref reader, frame, new(frame.Y, frame.Y16, frame.Width, luma), lumaSet, lumaModels, picture, cancellationToken);
        if (!configuration.Chroma)
        {
            return;
        }

        var chroma = Subsample(luma, configuration, frame);
        var chromaSet = configuration.Quantizers[header.ChromaSet];
        var models = picture.Prepare(context, chromaSet, chroma: true);
        ReadRangePlane(ref reader, frame, new(frame.U, frame.U16, frame.ChromaWidth, chroma), chromaSet, models, picture, cancellationToken);
        ReadRangePlane(ref reader, frame, new(frame.V, frame.V16, frame.ChromaWidth, chroma), chromaSet, models, picture, cancellationToken);
    }

    /// <summary>Dispatches a range-coded plane to the row reader for its sample precision.</summary>
    /// <param name="reader">The slice's range reader.</param>
    /// <param name="frame">The picture declaring the sample precision.</param>
    /// <param name="target">The plane storage and rectangle.</param>
    /// <param name="quantizer">The gradient context table.</param>
    /// <param name="models">The reusable adaptive states.</param>
    /// <param name="picture">The owner of the zero border rows.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void ReadRangePlane(
        ref Ffv1RangeReader reader,
        VideoFrame frame,
        in Ffv1SliceDecoderRangePlane target,
        Ffv1QuantizationSet quantizer,
        scoped Span<byte> models,
        Ffv1PictureState picture,
        CancellationToken cancellationToken)
    {
        if (frame.BitsPerSample == VideoFrame.ByteSampleBits)
        {
            ReadPlane(ref reader, new(target.Bytes, target.Stride, target.Slice), quantizer, models, picture.Zeros, cancellationToken);
            return;
        }

        Ffv1WideDecoder.ReadPlane(ref reader, target, quantizer, models, picture.WideZeros, new(frame.BitsPerSample), cancellationToken);
    }

    /// <summary>Decodes the Golomb-Rice data after the range-coded slice header.</summary>
    /// <param name="reader">The range reader positioned before the sentinel.</param>
    /// <param name="configuration">The shared pixel layout and quantizers.</param>
    /// <param name="header">The slice region and models.</param>
    /// <param name="context">The adaptive model storage owned by the slice.</param>
    /// <param name="frame">The picture to fill.</param>
    /// <param name="picture">The shared decoder workspace.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void ReadRice(
        ref Ffv1RangeReader reader,
        Ffv1DecodingConfiguration configuration,
        Ffv1SliceHeader header,
        Ffv1SliceContext context,
        VideoFrame frame,
        Ffv1PictureState picture,
        CancellationToken cancellationToken)
    {
        var bits = reader.ReadRiceTail();
        var luma = Project(header.Region, configuration.Grid, frame.Width, frame.Height);
        var lumaSet = configuration.Quantizers[header.LumaSet];
        var zeros = picture.Zeros;
        Ffv1RiceRows.ReadPlane(ref bits, new(frame.Y, frame.Width, luma), lumaSet, picture.PrepareRice(context, lumaSet, chroma: false), zeros, cancellationToken);
        if (configuration.Chroma)
        {
            var chroma = Subsample(luma, configuration, frame);
            var chromaSet = configuration.Quantizers[header.ChromaSet];
            var models = picture.PrepareRice(context, chromaSet, chroma: true);
            Ffv1RiceRows.ReadPlane(ref bits, new(frame.U, frame.ChromaWidth, chroma), chromaSet, models, zeros, cancellationToken);
            Ffv1RiceRows.ReadPlane(ref bits, new(frame.V, frame.ChromaWidth, chroma), chromaSet, models, zeros, cancellationToken);
        }

        Ffv1RiceRows.CheckPadding(ref bits);
    }

    /// <summary>Projects the grid rectangle into a full-resolution plane.</summary>
    /// <param name="region">The slice's rectangle in grid units.</param>
    /// <param name="grid">The grid dimensions.</param>
    /// <param name="width">The full plane width.</param>
    /// <param name="height">The full plane height.</param>
    /// <returns>The sample rectangle.</returns>
    private static Ffv1Slice Project(Ffv1SliceRegion region, Ffv1SliceGrid grid, int width, int height)
    {
        var x = (region.Column * width) / grid.Columns;
        var y = (region.Row * height) / grid.Rows;
        var endX = ((region.Column + region.Columns) * width) / grid.Columns;
        var endY = ((region.Row + region.Rows) * height) / grid.Rows;
        return new(region.Column, region.Row, x, y, endX - x, endY - y);
    }

    /// <summary>Computes the chroma rectangle using the rounded plane sizes in RFC 9043 §§4.7.2 and 4.8.1.</summary>
    /// <param name="luma">The rectangle in luma samples.</param>
    /// <param name="configuration">The chroma subsampling.</param>
    /// <param name="frame">The frame's plane dimensions.</param>
    /// <returns>The corresponding chroma rectangle.</returns>
    /// <exception cref="InvalidDataException">A boundary splits a chroma sample between slices.</exception>
    private static Ffv1Slice Subsample(Ffv1Slice luma, Ffv1DecodingConfiguration configuration, VideoFrame frame)
    {
        var horizontal = configuration.HorizontalShift;
        var vertical = configuration.VerticalShift;
        var right = luma.X + luma.Width;
        var bottom = luma.Y + luma.Height;
        if (SplitsSample(luma.X, right, frame.Width, horizontal) || SplitsSample(luma.Y, bottom, frame.Height, vertical))
        {
            throw new InvalidDataException("An FFV1 slice boundary splits a chroma sample.");
        }

        return new(luma.Column, luma.Row, luma.X >> horizontal, luma.Y >> vertical, ((luma.Width - 1) >> horizontal) + 1, ((luma.Height - 1) >> vertical) + 1);
    }

    /// <summary>Checks that internal edges do not split a subsampled chroma sample.</summary>
    /// <param name="start">The first sample in the rectangle.</param>
    /// <param name="end">The first sample after the rectangle.</param>
    /// <param name="length">The full luma dimension.</param>
    /// <param name="shift">The subsampling exponent.</param>
    /// <returns>Whether an internal edge is not aligned.</returns>
    private static bool SplitsSample(int start, int end, int length, int shift)
    {
        var mask = (1 << shift) - 1;
        return (start & mask) != 0 || (end != length && (end & mask) != 0);
    }

    /// <summary>Reconstructs rows directly into their final sample storage.</summary>
    /// <param name="reader">The slice's range decoder.</param>
    /// <param name="destination">The plane and rectangle being reconstructed.</param>
    /// <param name="quantizer">The gradient context table.</param>
    /// <param name="models">The reusable adaptive states.</param>
    /// <param name="zeros">An all-zero sample row.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="InvalidDataException">The slice ended inside a coded row.</exception>
    private static void ReadPlane(
        ref Ffv1RangeReader reader,
        in Ffv1SliceDecoderPlane destination,
        Ffv1QuantizationSet quantizer,
        scoped Span<byte> models,
        scoped ReadOnlySpan<byte> zeros,
        CancellationToken cancellationToken)
    {
        var (pixels, stride, slice) = destination;
        var offset = (slice.Y * stride) + slice.X;
        var above = zeros[..slice.Width];
        var older = above;
        for (var row = 0; row < slice.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = pixels.AsSpan(offset, slice.Width);
            ReadRow(ref reader, target, above, older, quantizer, models);
            if (!reader.IsValid)
            {
                throw new InvalidDataException("An FFV1 slice ended inside a coded row.");
            }

            older = above;
            above = target;
            offset += stride;
        }
    }

    /// <summary>Decodes residuals from gradients and adds back the median predictor for one row.</summary>
    /// <param name="reader">The slice's range decoder.</param>
    /// <param name="target">The current row to fill.</param>
    /// <param name="above">The preceding row, or zero at the top border.</param>
    /// <param name="older">The row two rows above the current row.</param>
    /// <param name="quantizer">The gradient tables.</param>
    /// <param name="models">The reusable adaptive states.</param>
    private static void ReadRow(
        ref Ffv1RangeReader reader,
        scoped Span<byte> target,
        scoped ReadOnlySpan<byte> above,
        scoped ReadOnlySpan<byte> older,
        Ffv1QuantizationSet quantizer,
        scoped Span<byte> models)
    {
        var left = above[0];
        var diagonal = older[0];
        byte farLeft = 0;
        ref var contexts = ref MemoryMarshal.GetReference(models);
        for (var column = 0; column < target.Length; column++)
        {
            var top = above[column];
            var context = quantizer.ContextCount == 1 ? 0 : Ffv1Prediction.Context(quantizer.Values, left, diagonal, top, above[Math.Min(column + 1, above.Length - 1)], farLeft, older[column]);

            // The quantization runs bound every absolute context to an initialized 32-byte group.
            var difference = reader.ReadDifference(ref Unsafe.Add(ref contexts, Math.Abs(context) * Ffv1RangeStates.SymbolContexts));
            var prediction = Ffv1Prediction.Median(left, top, diagonal);
            var sample = (byte)(prediction + (context < 0 ? -difference : difference));
            target[column] = sample;
            farLeft = left;
            left = sample;
            diagonal = top;
        }
    }
}
