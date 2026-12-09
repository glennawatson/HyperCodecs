// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Composes regions and copies refinement references without expanding packed pixels.</summary>
internal static class PackedRegionRows
{
    /// <summary>The number of most-significant-bit-first pixels in one byte.</summary>
    internal const int BytePixels = 8;

    /// <summary>The exclusive or code in the T.88 combination operator tables.</summary>
    internal const byte ExclusiveOr = 2;

    /// <summary>The code for replacing the destination with the incoming bits (T.88 §6.1.7).</summary>
    internal const byte Replace = 4;

    /// <summary>Combines a bounded window of black-one pixels with a packed destination row.</summary>
    /// <param name="source">The region or reference row.</param>
    /// <param name="destination">The row receiving the pixels.</param>
    /// <param name="sourceStart">The first source bit in row order.</param>
    /// <param name="destinationStart">The first destination bit in row order.</param>
    /// <param name="width">The number of visible pixels to combine.</param>
    /// <param name="operation">The JBIG2 composition operator.</param>
    internal static void Combine(ReadOnlySpan<byte> source, Span<byte> destination, int sourceStart, int destinationStart, int width, byte operation)
    {
        const int ByteMask = BytePixels - 1;
        if (width >= BytePixels && ((sourceStart | destinationStart) & ByteMask) == 0)
        {
            var bytes = width / BytePixels;
            CombineAligned(source.Slice(sourceStart / BytePixels, bytes), destination.Slice(destinationStart / BytePixels, bytes), operation);
            var pixels = bytes * BytePixels;
            sourceStart += pixels;
            destinationStart += pixels;
            width -= pixels;
        }

        while (width > 0)
        {
            var shift = destinationStart & ByteMask;
            var count = Math.Min(width, BytePixels - shift);
            var mask = (byte)(((byte.MaxValue << (BytePixels - count)) & byte.MaxValue) >> shift);
            var incoming = (byte)(ReadByte(source, sourceStart, count) >> shift);
            ref var target = ref destination[destinationStart / BytePixels];
            target = (byte)((target & ~mask) | (CombineByte(target, incoming, operation) & mask));
            sourceStart += count;
            destinationStart += count;
            width -= count;
        }
    }

    /// <summary>Changes native black-one storage into PDF samples and clears the unused row-end bits.</summary>
    /// <param name="pixels">The complete packed page.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void WritePdfPolarity(Span<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        var stride = BilevelBitmap.GetStride(size.Width);
        var remainder = size.Width & (BytePixels - 1);
        var mask = remainder == 0 ? byte.MaxValue : (byte)(byte.MaxValue << (BytePixels - remainder));
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels.Slice(y * stride, stride);
            var index = 0;
            if (Vector.IsHardwareAccelerated)
            {
                for (; index <= row.Length - Vector<byte>.Count; index += Vector<byte>.Count)
                {
                    (~new Vector<byte>(row[index..])).CopyTo(row[index..]);
                }
            }

            for (; index < row.Length; index++)
            {
                row[index] = (byte)~row[index];
            }

            row[^1] &= mask;
        }
    }

    /// <summary>Combines a run of complete destination bytes.</summary>
    /// <param name="source">The aligned incoming bytes.</param>
    /// <param name="destination">The destination bytes covered by the region.</param>
    /// <param name="operation">The JBIG2 composition operator.</param>
    private static void CombineAligned(ReadOnlySpan<byte> source, Span<byte> destination, byte operation)
    {
        if (operation == Replace)
        {
            source.CopyTo(destination);
            return;
        }

        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; index <= source.Length - Vector<byte>.Count; index += Vector<byte>.Count)
            {
                var left = new Vector<byte>(destination[index..]);
                var right = new Vector<byte>(source[index..]);
                CombineVector(left, right, operation).CopyTo(destination[index..]);
            }
        }

        for (; index < source.Length; index++)
        {
            destination[index] = CombineByte(destination[index], source[index], operation);
        }
    }

    /// <summary>Reads up to eight bits and moves them to the top of the result.</summary>
    /// <param name="source">The packed row.</param>
    /// <param name="start">The first bit to read.</param>
    /// <param name="count">The number of required bits.</param>
    /// <returns>The top-aligned bits.</returns>
    private static byte ReadByte(ReadOnlySpan<byte> source, int start, int count)
    {
        var index = start / BytePixels;
        var shift = start & (BytePixels - 1);
        var bits = source[index] << shift;
        if (shift + count > BytePixels)
        {
            bits |= source[index + 1] >> (BytePixels - shift);
        }

        return (byte)bits;
    }

    /// <summary>Applies the operator to one packed byte.</summary>
    /// <param name="left">The current destination.</param>
    /// <param name="right">The incoming region.</param>
    /// <param name="operation">The JBIG2 composition operator.</param>
    /// <returns>The combined bits.</returns>
    private static byte CombineByte(byte left, byte right, byte operation)
    {
        const byte ExclusiveNor = 3;
        return operation switch
        {
            0 => (byte)(left | right),
            1 => (byte)(left & right),
            ExclusiveOr => (byte)(left ^ right),
            ExclusiveNor => (byte)~(left ^ right),
            _ => right,
        };
    }

    /// <summary>Applies the operator to a vector of packed bytes.</summary>
    /// <param name="left">The current destination.</param>
    /// <param name="right">The incoming region.</param>
    /// <param name="operation">The JBIG2 composition operator.</param>
    /// <returns>The combined bits.</returns>
    private static Vector<byte> CombineVector(Vector<byte> left, Vector<byte> right, byte operation) => operation switch
    {
        0 => left | right,
        1 => left & right,
        ExclusiveOr => left ^ right,
        _ => ~(left ^ right),
    };
}
