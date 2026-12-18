// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes the precinct tag trees defined in T.800 B.10.2.</summary>
internal static class Jpeg2000TagTree
{
    /// <summary>The maximum levels for a default precinct partitioned into four-sample code-blocks.</summary>
    internal const int MaximumLevels = 14;

    /// <summary>The known bit for trees read only in the first quality layer.</summary>
    internal const int ByteKnown = 0x80;

    /// <summary>The known bit for trees that support the full unsigned 16-bit layer count.</summary>
    internal const int LayerKnown = 1 << 16;

    /// <summary>Counts the nodes needed to hold a nonempty grid and its successive minima.</summary>
    /// <param name="grid">The number of code-blocks on each axis.</param>
    /// <returns>The number of node states to reserve.</returns>
    internal static int Count(ImageSize grid)
    {
        var (width, height) = grid;
        var count = width * height;
        while (width > 1 || height > 1)
        {
            width = HalfCeiling(width);
            height = HalfCeiling(height);
            count += width * height;
        }

        return count;
    }

    /// <summary>Places the leaf grid first and the root last in the node storage.</summary>
    /// <param name="grid">The nonempty leaf grid.</param>
    /// <param name="levels">The caller's storage for the level offsets and strides.</param>
    /// <returns>The number of tree levels.</returns>
    internal static int Describe(ImageSize grid, Span<Jpeg2000TagTreeLevel> levels)
    {
        var (width, height) = grid;
        var start = 0;
        var count = 0;
        while (true)
        {
            levels[count] = new(start, width);
            count++;
            if (width == 1 && height == 1)
            {
                return count;
            }

            start += width * height;
            width = HalfCeiling(width);
            height = HalfCeiling(height);
        }
    }

    /// <summary>Queries a leaf, retaining the answers that neighboring blocks share.</summary>
    /// <typeparam name="T">The unsigned byte or integer used to store nodes.</typeparam>
    /// <param name="bits">The current position in the packet header.</param>
    /// <param name="nodes">The zero-initialized states or answers from earlier queries.</param>
    /// <param name="levels">The strides and starts of the levels from leaves to root.</param>
    /// <param name="x">The column of the leaf.</param>
    /// <param name="y">The row of the leaf.</param>
    /// <param name="limit">Stops reading once the value is known to be at least this large.</param>
    /// <param name="known">The bit marking an exact node value.</param>
    /// <returns>The known value, or the limit when that bound is reached.</returns>
    internal static int Read<T>(
        scoped ref Jpeg2000PacketHeaderBits bits,
        scoped Span<T> nodes,
        scoped ReadOnlySpan<Jpeg2000TagTreeLevel> levels,
        int x,
        int y,
        int limit,
        int known)
        where T : unmanaged, IBinaryInteger<T>
    {
        var lower = 0;
        for (var shift = levels.Length - 1; shift >= 0; shift--)
        {
            var (offset, width) = levels[shift];
            ref var state = ref nodes[offset + ((y >> shift) * width) + (x >> shift)];
            var packed = int.CreateTruncating(state);
            if ((packed & known) != 0)
            {
                lower = packed & ~known;
                continue;
            }

            lower = Math.Max(lower, packed);
            while (lower < limit && bits.ReadBit() == 0)
            {
                lower++;
            }

            if (lower >= limit)
            {
                state = T.CreateTruncating(lower);
                return lower;
            }

            state = T.CreateTruncating(known | lower);
        }

        return lower;
    }

    /// <summary>Computes one axis of the next coarser tree level.</summary>
    /// <param name="length">The current axis length.</param>
    /// <returns>The upper half of the length.</returns>
    private static int HalfCeiling(int length) => ((length - 1) >> 1) + 1;
}
