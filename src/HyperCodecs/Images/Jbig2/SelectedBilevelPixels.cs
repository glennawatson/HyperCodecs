// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Checks whether substituted glyphs actually change the composed PDF image.</summary>
internal static class SelectedBilevelPixels
{
    /// <summary>Determines losslessness after composing overlapping glyphs, ignoring row padding.</summary>
    /// <param name="page">The original packed PDF samples.</param>
    /// <param name="layout">The chosen glyph placements and bitmaps.</param>
    /// <param name="index">The zero-based page number in the batch.</param>
    /// <param name="scratch">Reusable packed output storage, rented only when substitutions exist.</param>
    /// <param name="cancellationToken">Cancels composition or comparison.</param>
    /// <returns>True when the composed region preserves every visible input sample.</returns>
    internal static bool Preserves(in Jbig2BilevelPage page, scoped in BilevelSymbolLayout layout, int index, ref byte[]? scratch, CancellationToken cancellationToken)
    {
        var (substituted, inkDelta) = layout.GetVariation(index, cancellationToken);
        if (!substituted)
        {
            return true;
        }

        // The original connected components are disjoint. OR cannot make fewer proposed black pixels add up to the original count.
        if (inkDelta < 0)
        {
            return false;
        }

        var length = page.Pixels.Length;
        if (scratch is null || scratch.Length < length)
        {
            var next = ArrayPool<byte>.Shared.Rent(length);
            if (scratch is not null)
            {
                ArrayPool<byte>.Shared.Return(scratch);
            }

            scratch = next;
        }

        var pixels = scratch.AsSpan(0, length);
        pixels.Clear();
        foreach (var instance in layout.PageInstances(index))
        {
            var glyph = layout.GetRepresentative(instance.Identifier);
            var size = layout.Symbols[instance.Identifier].Size;
            SymbolComposition.Draw(glyph, size, new(instance.X, instance.Y, 0), page.Size, pixels, cancellationToken);
        }

        return EqualVisible(page.Pixels.Span, pixels, page.Size, cancellationToken);
    }

    /// <summary>Compares the decoded black-one rows to complementary white-one samples.</summary>
    /// <param name="original">The source PDF samples.</param>
    /// <param name="rendered">The selected glyphs composed with black-one polarity.</param>
    /// <param name="size">The visible raster dimensions.</param>
    /// <param name="cancellationToken">Cancels comparison.</param>
    /// <returns>True if all visible bits are complementary.</returns>
    private static bool EqualVisible(ReadOnlySpan<byte> original, ReadOnlySpan<byte> rendered, ImageSize size, CancellationToken cancellationToken)
    {
        const int Bits = PackedRegionRows.BytePixels;
        var stride = BilevelBitmap.GetStride(size.Width);
        var mask = (byte)(byte.MaxValue << (-size.Width & (Bits - 1)));
        for (var offset = 0; offset < original.Length; offset += stride)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var left = original.Slice(offset, stride);
            var right = rendered.Slice(offset, stride);
            if (((left[^1] ^ right[^1]) & mask) != mask || !Complementary(left[..^1], right[..^1]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks the complete bytes of a scan line in their opposing polarities.</summary>
    /// <param name="left">The white-one source bytes.</param>
    /// <param name="right">The black-one composed bytes.</param>
    /// <returns>Whether all bits in corresponding bytes differ.</returns>
    private static bool Complementary(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; index <= left.Length - Vector<byte>.Count; index += Vector<byte>.Count)
            {
                var source = new Vector<byte>(left[index..]);
                var output = new Vector<byte>(right[index..]);
                if (!Vector.EqualsAll(source, ~output))
                {
                    return false;
                }
            }
        }

        for (; index < left.Length; index++)
        {
            if ((left[index] ^ right[index]) != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }
}
