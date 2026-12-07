// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Copies visible packed rows and normalizes the TIFF FillOrder and photometric polarity.</summary>
internal static class TiffBilevelRows
{
    /// <summary>Transfers the visible portion of a packed strip or tile (TIFF 6.0 §§3, 8 and 15).</summary>
    /// <param name="samples">The stored segment samples, possibly aliased with <paramref name="target"/> for a strip.</param>
    /// <param name="target">The page output starting at the segment's first visible row.</param>
    /// <param name="transfer">The row lengths, placement and polarity.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    internal static void Write(ReadOnlySpan<byte> samples, Span<byte> target, in TiffBilevelTransfer transfer, CancellationToken cancellationToken)
    {
        var size = transfer.Rectangle;
        var visibleBytes = ImageSize.BilevelRowBytes(size.Width);
        var unusedBits = (TiffSampleLayout.ByteBits - (size.Width % TiffSampleLayout.ByteBits)) % TiffSampleLayout.ByteBits;
        var mask = unchecked((byte)(byte.MaxValue << unusedBits));
        if (visibleBytes == transfer.TargetStride && visibleBytes == transfer.SourceStride)
        {
            var length = visibleBytes * size.Height;
            Copy(samples[..length], target[..length], transfer.Invert, transfer.Reverse, cancellationToken);
            if (unusedBits != 0)
            {
                for (var end = visibleBytes - 1; end < length; end += visibleBytes)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    target[end] &= mask;
                }
            }

            return;
        }

        // TIFF tiles start at a multiple of sixteen columns, so no shift between bytes is needed.
        var x = size.X / TiffSampleLayout.ByteBits;
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = target.Slice((y * transfer.TargetStride) + x, visibleBytes);
            Copy(samples.Slice(y * transfer.SourceStride, visibleBytes), row, transfer.Invert, transfer.Reverse, cancellationToken);
            row[^1] &= mask;
        }
    }

    /// <summary>Copies a packed span without interpreting invisible padding as a pixel.</summary>
    /// <param name="source">The possibly reversed or inverted source bytes.</param>
    /// <param name="destination">The equally sized output bytes.</param>
    /// <param name="invert">Whether to complement the source.</param>
    /// <param name="reverse">Whether to reverse each input byte.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    private static void Copy(ReadOnlySpan<byte> source, Span<byte> destination, bool invert, bool reverse, CancellationToken cancellationToken)
    {
        if (reverse)
        {
            TiffCompression.ReverseBytes(source, destination, invert ? byte.MaxValue : (byte)0, cancellationToken);
        }
        else if (invert)
        {
            PackedByteRows.CopyInverted(source, destination, cancellationToken);
        }
        else
        {
            source.CopyTo(destination);
        }
    }
}
