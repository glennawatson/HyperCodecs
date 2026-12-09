// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Bit reading rules that MPEG-4 Visual adds to <see cref="MostSignificantBitReader"/>.</summary>
internal static class Mpeg4Bits
{
    /// <summary>The most bits <see cref="MostSignificantBitReader.Skip"/> accepts at once.</summary>
    private const int SkipChunk = 32;

    /// <summary>Reads a number of a given size whose first bit is 1 for positive values; negative values are stored as their value plus 2 to the power of the size minus one.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="size">The number of bits, from 1 to 31.</param>
    /// <returns>The signed value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ReadFolded(scoped ref MostSignificantBitReader bits, int size)
    {
        var value = (int)bits.Read(size);
        return (value >> (size - 1)) != 0 ? value : value - ((1 << size) - 1);
    }

    /// <summary>Skips any number of bits.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="count">The number of bits.</param>
    internal static void Skip(scoped ref MostSignificantBitReader bits, int count)
    {
        for (var remaining = count; remaining > 0; remaining -= SkipChunk)
        {
            bits.Skip(Math.Min(remaining, SkipChunk));
        }
    }
}
