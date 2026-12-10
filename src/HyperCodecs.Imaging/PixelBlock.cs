// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>A 4 by 4 block of four-byte pixels held as four row vectors.</summary>
/// <param name="Row0">The first row.</param>
/// <param name="Row1">The second row.</param>
/// <param name="Row2">The third row.</param>
/// <param name="Row3">The fourth row.</param>
[DebuggerDisplay("PixelBlock Row0 {Row0}, Row1 {Row1}, Row2 {Row2}, Row3 {Row3}")]
internal readonly record struct PixelBlock(Vector128<uint> Row0, Vector128<uint> Row1, Vector128<uint> Row2, Vector128<uint> Row3)
{
    /// <summary>Gets the block with every row in reverse order.</summary>
    internal PixelBlock Mirrored
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var reverse = Vector128.Create(0x3U, 0x2, 0x1, 0x0);
            return new(Vector128.Shuffle(Row0, reverse), Vector128.Shuffle(Row1, reverse), Vector128.Shuffle(Row2, reverse), Vector128.Shuffle(Row3, reverse));
        }
    }

    /// <summary>Gets the block with rows and columns swapped.</summary>
    internal PixelBlock Transposed
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            var even = Vector128.Create(uint.MaxValue, 0, uint.MaxValue, 0);
            var swapPairs = Vector128.Create(0x1U, 0x0, 0x3, 0x2);

            // Interleave pairs of rows into [a0 b0 a2 b2] and [a1 b1 a3 b3].
            var ab02 = Vector128.ConditionalSelect(even, Row0, Vector128.Shuffle(Row1, swapPairs)).AsUInt64();
            var ab13 = Vector128.ConditionalSelect(even, Vector128.Shuffle(Row0, swapPairs), Row1).AsUInt64();
            var cd02 = Vector128.ConditionalSelect(even, Row2, Vector128.Shuffle(Row3, swapPairs)).AsUInt64();
            var cd13 = Vector128.ConditionalSelect(even, Vector128.Shuffle(Row2, swapPairs), Row3).AsUInt64();

            // Join halves: the first column is the low half of ab02 then the low half of cd02, and so on.
            var low = Vector128.Create(ulong.MaxValue, 0);
            var swapHalves = Vector128.Create(1UL, 0);
            return new(
                Vector128.ConditionalSelect(low, ab02, Vector128.Shuffle(cd02, swapHalves)).AsUInt32(),
                Vector128.ConditionalSelect(low, ab13, Vector128.Shuffle(cd13, swapHalves)).AsUInt32(),
                Vector128.ConditionalSelect(low, Vector128.Shuffle(ab02, swapHalves), cd02).AsUInt32(),
                Vector128.ConditionalSelect(low, Vector128.Shuffle(ab13, swapHalves), cd13).AsUInt32());
        }
    }

    /// <summary>Loads four runs of four pixels.</summary>
    /// <param name="pixels">The first pixel of the source.</param>
    /// <param name="first">The index of the first run.</param>
    /// <param name="step">The distance from one run to the next.</param>
    /// <returns>The block, one run per row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static PixelBlock Load(ref uint pixels, long first, long step)
    {
        var second = first + step;
        var third = second + step;
        return new(
            Vector128.LoadUnsafe(ref pixels, (nuint)first),
            Vector128.LoadUnsafe(ref pixels, (nuint)second),
            Vector128.LoadUnsafe(ref pixels, (nuint)third),
            Vector128.LoadUnsafe(ref pixels, (nuint)(third + step)));
    }

    /// <summary>Stores the rows four destination rows apart.</summary>
    /// <param name="pixels">The first pixel of the destination.</param>
    /// <param name="first">The index of the first row's first pixel.</param>
    /// <param name="step">The distance from one row to the next.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Store(ref uint pixels, nuint first, nuint step)
    {
        var second = first + step;
        var third = second + step;
        Row0.StoreUnsafe(ref pixels, first);
        Row1.StoreUnsafe(ref pixels, second);
        Row2.StoreUnsafe(ref pixels, third);
        Row3.StoreUnsafe(ref pixels, third + step);
    }
}
