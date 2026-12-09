// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Refines high throughput coefficients using the four-column and four-row order in T.814 7.4 and 7.5.</summary>
internal static class Jpeg2000HighThroughputRefinement
{
    /// <summary>The number of low bits used for the refinement value and indicator.</summary>
    internal const int TagBits = 2;

    /// <summary>The number of columns whose significance bits precede their sign bits.</summary>
    private const int ColumnGroup = 4;

    /// <summary>The largest refinement segment permitted by T.814 7.1.1 is one less than this value.</summary>
    private const int SegmentLimit = 2047;

    /// <summary>The lowest tagged magnitude of a cleanup-significant sample.</summary>
    private const int CleanupSignificant = 1 << TagBits;

    /// <summary>The tag for a newly significant sample, with refinement indicator and value both set.</summary>
    private const int Propagated = CleanupSignificant - 1;

    /// <summary>Fills the low coefficient bits with the refinement value and its indicator.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The cleanup coefficients already shifted to reserve two tag bits.</param>
    /// <param name="segment">The shared SigProp and MagRef byte segment.</param>
    /// <param name="causal">Whether propagation cannot see the next stripe from its last row.</param>
    /// <param name="refineSignificant">Whether the last pass is MagRef.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The shared refinement segment exceeds its permitted size.</exception>
    internal static void Decode<T>(Jpeg2000HighThroughputRectangle<T> block, ReadOnlySpan<byte> segment, bool causal, bool refineSignificant, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        if (segment.Length >= SegmentLimit)
        {
            throw new InvalidDataException("Invalid JPEG 2000 HT refinement segment.");
        }

        Jpeg2000HighThroughputCoding.ValidateSegment(segment);
        var propagation = new Jpeg2000HighThroughputForwardBits(segment, false);
        for (var y = 0; y < block.Height; y += Jpeg2000Block.StripeRows)
        {
            token.ThrowIfCancellationRequested();
            var stripeEnd = Math.Min(y + Jpeg2000Block.StripeRows, block.Height);
            for (var x = 0; x < block.Width; x += ColumnGroup)
            {
                var scan = new Stripe(y, stripeEnd, x, Math.Min(x + ColumnGroup, block.Width));
                var becameSignificant = Propagate(block, scan, causal, ref propagation);
                ReadSigns(block, scan, becameSignificant, ref propagation);
            }
        }

        if (refineSignificant)
        {
            ReadRefinement(block, segment, token);
        }
    }

    /// <summary>Reads the significance decisions for one column group before its signs.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The coefficient rectangle.</param>
    /// <param name="group">The current stripe and columns.</param>
    /// <param name="causal">Whether to omit the next stripe from the context.</param>
    /// <param name="bits">The forward refinement stream.</param>
    /// <returns>A bitmap of positions that need a sign bit.</returns>
    private static uint Propagate<T>(scoped Jpeg2000HighThroughputRectangle<T> block, Stripe group, bool causal, scoped ref Jpeg2000HighThroughputForwardBits bits)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        var height = causal ? group.Bottom : block.Height;
        var becameSignificant = 0U;
        for (var x = group.Left; x < group.Right; x++)
        {
            var left = Math.Max(0, x - 1);
            var right = Math.Min(x + 1, block.Width - 1);
            for (var y = group.Top; y < group.Bottom; y++)
            {
                ref var sample = ref block.GetRow(y)[x];
                if (sample != T.Zero || !HasNeighbour(block, y, height, new(left, x, right)) || bits.Read(1) == 0)
                {
                    continue;
                }

                sample = T.CreateTruncating(Propagated);
                becameSignificant |= 1U << (((x - group.Left) * Jpeg2000Block.StripeRows) + y - group.Top);
            }
        }

        return becameSignificant;
    }

    /// <summary>Reads signs in the same scan order as the corresponding significance decisions.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The coefficient rectangle.</param>
    /// <param name="group">The current stripe and columns.</param>
    /// <param name="becameSignificant">The signs due in column-major order.</param>
    /// <param name="bits">The forward refinement bit-stream.</param>
    private static void ReadSigns<T>(scoped Jpeg2000HighThroughputRectangle<T> block, Stripe group, uint becameSignificant, scoped ref Jpeg2000HighThroughputForwardBits bits)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        while (becameSignificant != 0)
        {
            var offset = BitOperations.TrailingZeroCount(becameSignificant);
            becameSignificant &= becameSignificant - 1;
            if (bits.Read(1) == 0)
            {
                continue;
            }

            var x = group.Left + (offset / Jpeg2000Block.StripeRows);
            var y = group.Top + (offset % Jpeg2000Block.StripeRows);
            block.GetRow(y)[x] = T.CreateTruncating(-Propagated);
        }
    }

    /// <summary>Checks the propagation neighbourhood without requiring a separate significance plane.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The code-block being refined.</param>
    /// <param name="y">The sample row.</param>
    /// <param name="bottom">The last reachable row plus one.</param>
    /// <param name="columns">The in-bounds horizontal window.</param>
    /// <returns>Whether a neighbour is cleanup-significant or has just propagated.</returns>
    private static bool HasNeighbour<T>(Jpeg2000HighThroughputRectangle<T> block, int y, int bottom, Columns columns)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        var last = Math.Min(y + 1, bottom - 1);
        for (var row = Math.Max(0, y - 1); row <= last; row++)
        {
            var line = block.GetRow(row);
            if ((line[columns.Left] | line[columns.Centre] | line[columns.Right]) != T.Zero)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Refines only cleanup-significant coefficients using the opposite end of the segment.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The signed, tagged coefficients in the block.</param>
    /// <param name="segment">The bounded refinement bytes.</param>
    /// <param name="token">Cancels reading.</param>
    private static void ReadRefinement<T>(Jpeg2000HighThroughputRectangle<T> block, ReadOnlySpan<byte> segment, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        var bits = new Jpeg2000HighThroughputBackwardBits(segment, true);
        for (var start = 0; start < block.Height; start += Jpeg2000Block.StripeRows)
        {
            token.ThrowIfCancellationRequested();
            RefineStripe(block, start, Math.Min(start + Jpeg2000Block.StripeRows, block.Height), ref bits);
        }
    }

    /// <summary>Appends the refinement bit and its indicator in stripe order.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="block">The signed, tagged coefficients in the block.</param>
    /// <param name="start">The first stripe row.</param>
    /// <param name="end">The exclusive end of the stripe.</param>
    /// <param name="bits">The backward refinement stream.</param>
    private static void RefineStripe<T>(scoped Jpeg2000HighThroughputRectangle<T> block, int start, int end, scoped ref Jpeg2000HighThroughputBackwardBits bits)
        where T : unmanaged, IBinaryInteger<T>, ISignedNumber<T>
    {
        var significant = T.CreateTruncating(CleanupSignificant);
        for (var x = 0; x < block.Width; x++)
        {
            for (var y = start; y < end; y++)
            {
                ref var sample = ref block.GetRow(y)[x];
                if (T.Abs(sample) < significant)
                {
                    continue;
                }

                var tag = T.CreateTruncating(((int)bits.Read(1) << 1) | 1);
                sample += T.IsNegative(sample) ? -tag : tag;
            }
        }
    }

    /// <summary>Bounds a column group within a four-line stripe.</summary>
    /// <param name="Top">The first stripe row.</param>
    /// <param name="Bottom">The exclusive end of the stripe rows.</param>
    /// <param name="Left">The first column in the group.</param>
    /// <param name="Right">The exclusive end of the columns.</param>
    private readonly record struct Stripe(int Top, int Bottom, int Left, int Right);

    /// <summary>Holds the three in-bounds columns in a propagation neighbourhood.</summary>
    /// <param name="Left">The left neighbour, clamped to the block.</param>
    /// <param name="Centre">The current sample column.</param>
    /// <param name="Right">The right neighbour, clamped to the block.</param>
    private readonly record struct Columns(int Left, int Centre, int Right);
}
