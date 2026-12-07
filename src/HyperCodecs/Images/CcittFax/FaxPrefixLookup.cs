// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images;

/// <summary>Builds compact decoder tables indexed by a fixed-width lookahead.</summary>
internal static class FaxPrefixLookup
{
    /// <summary>The low bits that hold the actual codeword width.</summary>
    private const int WidthBits = 4;

    /// <summary>The bits occupied by the codeword width within a lookup value.</summary>
    private const int WidthMask = (1 << WidthBits) - 1;

    /// <summary>Fills every lookahead position that shares a codeword prefix.</summary>
    /// <param name="table">The target table, with one slot per lookahead value.</param>
    /// <param name="code">The codeword preceded by a width marker bit.</param>
    /// <param name="value">The nonnegative symbol associated with the codeword.</param>
    internal static void Add(Span<ushort> table, ushort code, int value)
    {
        var width = BitOperations.Log2(code);
        var suffix = BitOperations.Log2((uint)table.Length) - width;
        table.Slice((code ^ (1 << width)) << suffix, 1 << suffix).Fill((ushort)((value << WidthBits) | width));
    }

    /// <summary>Extracts the width of the codeword matched by the lookahead.</summary>
    /// <param name="entry">A nonzero table entry.</param>
    /// <returns>The number of bits to consume.</returns>
    internal static int GetWidth(ushort entry) => entry & WidthMask;

    /// <summary>Extracts the matched symbol.</summary>
    /// <param name="entry">A nonzero table entry.</param>
    /// <returns>The decoded run or mode value.</returns>
    internal static int GetValue(ushort entry) => entry >> WidthBits;
}
