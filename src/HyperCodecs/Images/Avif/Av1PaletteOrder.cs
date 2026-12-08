// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images.Avif;

/// <summary>Represents the palette permutation induced by the three adjacent pixels.</summary>
/// <param name="Packed">Up to three promoted indices in the low bytes, in coded order.</param>
/// <param name="Mask">The set of promoted palette indices.</param>
/// <param name="Count">The number of promoted indices.</param>
/// <param name="Context">The default probability row for this order.</param>
internal readonly record struct Av1PaletteOrder(uint Packed, uint Mask, int Count, int Context)
{
    /// <summary>The width of one packed index.</summary>
    private const int IndexBits = 8;

    /// <summary>Finds the set bit of the given rank without a bit-deposit instruction.</summary>
    /// <param name="available">The set of unpromoted palette indices.</param>
    /// <param name="rank">The zero-based rank among the set bits.</param>
    /// <returns>The palette index.</returns>
    internal static byte SelectUnused(uint available, int rank)
    {
        for (var skipped = 0; skipped < rank; skipped++)
        {
            available &= available - 1;
        }

        return (byte)BitOperations.TrailingZeroCount(available);
    }

    /// <summary>Maps a palette index to its position in the permutation.</summary>
    /// <param name="index">The palette index.</param>
    /// <returns>The coded symbol.</returns>
    internal int Encode(int index)
    {
        var bit = 1U << index;
        if ((Mask & bit) == 0)
        {
            return Count + index - BitOperations.PopCount(Mask & (bit - 1));
        }

        var order = Packed;
        for (var rank = 0; rank < Count - 1; rank++)
        {
            if ((byte)order == index)
            {
                return rank;
            }

            order >>= IndexBits;
        }

        return Count - 1;
    }

    /// <summary>Finds the palette index at the given position in the permutation.</summary>
    /// <param name="symbol">The coded symbol.</param>
    /// <returns>The palette index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte Decode(int symbol) => Decode(symbol, Bmi2.IsSupported);

    /// <summary>Resolves a symbol, choosing whether the unused-index search may use a parallel bit deposit.</summary>
    /// <param name="symbol">The decoded symbol.</param>
    /// <param name="deposit">Whether to use <see cref="Bmi2"/> parallel bit deposit.</param>
    /// <returns>The palette index.</returns>
    internal byte Decode(int symbol, bool deposit)
    {
        if (symbol < Count)
        {
            return (byte)(Packed >> (symbol * IndexBits));
        }

        var available = ~Mask;
        return deposit
            ? (byte)BitOperations.TrailingZeroCount(Bmi2.ParallelBitDeposit(1U << (symbol - Count), available))
            : SelectUnused(available, symbol - Count);
    }
}
