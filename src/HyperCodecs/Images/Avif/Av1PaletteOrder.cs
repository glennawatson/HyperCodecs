// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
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
    internal byte Decode(int symbol)
    {
        if (symbol < Count)
        {
            return (byte)(Packed >> (symbol * IndexBits));
        }

        var available = ~Mask;
        if (Bmi2.IsSupported)
        {
            return (byte)BitOperations.TrailingZeroCount(Bmi2.ParallelBitDeposit(1U << (symbol - Count), available));
        }

        for (var rank = Count; rank < symbol; rank++)
        {
            available &= available - 1;
        }

        return (byte)BitOperations.TrailingZeroCount(available);
    }
}
