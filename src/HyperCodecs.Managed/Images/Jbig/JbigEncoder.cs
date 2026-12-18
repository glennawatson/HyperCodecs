// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jbig;

/// <summary>Writes a standalone, single-progression JBIG1 image.</summary>
internal static class JbigEncoder
{
    /// <summary>The full stripe height specified by the T.85 basic profile.</summary>
    internal const int StripeRows = 128;

    /// <summary>The size of the scratch space used to batch encoded bytes.</summary>
    private const int BufferBytes = 256;

    /// <summary>The mask for the preceding pixels in the current three-line template.</summary>
    private const int HistoryMask = (1 << JbigBaseLayer.ThreeLineCurrentBits) - 1;

    /// <summary>The mask for checking cancellation inside non-typical rows.</summary>
    private const int CancellationMask = JbigBilevelInput.BlockSamples - 1;

    /// <summary>Appends fixed-height JBIG1 using the default three-line context and typical prediction.</summary>
    /// <param name="pixels">The exact top-down RGBA8 raster, limited to opaque black and white.</param>
    /// <param name="size">The number of columns and rows.</param>
    /// <param name="destination">The writer to receive the BIH and stripes.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain a partial image.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pixel span is not the exact length required by the dimensions.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();

        var samples = MemoryMarshal.Cast<byte, uint>(pixels);
        JbigBilevelInput.Validate(samples, cancellationToken);
        var header = destination.GetSpan(JbigHeader.ByteCount)[..JbigHeader.ByteCount];
        JbigHeader.WriteSequential(header, size, StripeRows);
        destination.Advance(JbigHeader.ByteCount);
        WriteStripes(samples, size, destination, cancellationToken);
    }

    /// <summary>Writes consecutive stripes while preserving their probability model and prediction state.</summary>
    /// <param name="samples">The validated RGBA8 pixels as native words.</param>
    /// <param name="size">The dimensions of the raster.</param>
    /// <param name="destination">The output after the BIH.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void WriteStripes(ReadOnlySpan<uint> samples, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        Span<byte> states = stackalloc byte[JbigBaseLayer.ContextCount];
        states.Clear();
        Span<byte> scratch = stackalloc byte[BufferBytes];
        var precedingTypical = false;
        for (var first = 0; first < size.Height; first += StripeRows)
        {
            var output = new JbigStripeWriter(destination, scratch, cancellationToken);
            var coder = new JbigArithmeticEncoder(output, states);
            var end = Math.Min(first + StripeRows, size.Height);
            for (var row = first; row < end; row++)
            {
                precedingTypical = WriteScanLine(ref coder, samples, size.Width, row, precedingTypical, cancellationToken);
            }

            coder.Finish();
            destination.Write([JbigMarkers.Escape, JbigMarkers.End]);
        }
    }

    /// <summary>Writes the typical prediction change bit followed by any unpredicted pixels.</summary>
    /// <param name="coder">The arithmetic encoder for the stripe.</param>
    /// <param name="samples">The validated RGBA8 pixels as native words.</param>
    /// <param name="width">The width of each scan line.</param>
    /// <param name="row">The scan line index.</param>
    /// <param name="precedingTypical">Whether the previous row used typical prediction.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>Whether the row was coded by typical prediction.</returns>
    private static bool WriteScanLine(
        scoped ref JbigArithmeticEncoder coder,
        scoped ReadOnlySpan<uint> samples,
        int width,
        int row,
        bool precedingTypical,
        CancellationToken cancellationToken)
    {
        var target = GetRow(samples, width, row);
        var previous = GetRow(samples, width, row - 1);
        var typical = JbigBilevelInput.IsTypical(target, previous, cancellationToken);
        coder.Write(JbigBaseLayer.ThreeLineTypicalContext, typical == precedingTypical ? 1 : 0);
        if (typical)
        {
            return true;
        }

        var older = GetRow(samples, width, row - JbigBaseLayer.OldRowDistance);
        WritePixels(ref coder, target, previous, older, cancellationToken);
        return false;
    }

    /// <summary>Writes each pixel using the three-line context shown in T.82 Figure 14.</summary>
    /// <param name="coder">The arithmetic encoder just after the line's prediction flag.</param>
    /// <param name="target">The row to encode.</param>
    /// <param name="previous">The preceding row or virtual white border.</param>
    /// <param name="older">The row above the preceding row or virtual white border.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void WritePixels(
        scoped ref JbigArithmeticEncoder coder,
        scoped ReadOnlySpan<uint> target,
        scoped ReadOnlySpan<uint> previous,
        scoped ReadOnlySpan<uint> older,
        CancellationToken cancellationToken)
    {
        var prior = (JbigBilevelInput.Sample(previous, 0) << 1) | JbigBilevelInput.Sample(previous, 1);
        var oldest = JbigBilevelInput.Sample(older, 0);
        var history = 0;
        for (var x = 0; x < target.Length; x++)
        {
            if ((x & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            prior = ((prior << 1) | JbigBilevelInput.Sample(previous, x + JbigBaseLayer.PreviousRight)) & JbigBaseLayer.ThreeLinePreviousMask;
            oldest = ((oldest << 1) | JbigBilevelInput.Sample(older, x + 1)) & JbigBaseLayer.OlderMask;
            var context = (oldest << JbigBaseLayer.ThreeLineRecentBits) | (prior << JbigBaseLayer.ThreeLineCurrentBits) | history;
            var value = JbigBilevelInput.Sample(target, x);
            coder.Write(context, value);
            history = ((history << 1) | value) & HistoryMask;
        }
    }

    /// <summary>Returns a row or an empty span for the virtual white border.</summary>
    /// <param name="samples">The validated RGBA8 pixels as native words.</param>
    /// <param name="width">The width of each scan line.</param>
    /// <param name="row">The requested row index.</param>
    /// <returns>The scan line or its background border.</returns>
    private static ReadOnlySpan<uint> GetRow(ReadOnlySpan<uint> samples, int width, int row) => row < 0 ? [] : samples.Slice(row * width, width);
}
