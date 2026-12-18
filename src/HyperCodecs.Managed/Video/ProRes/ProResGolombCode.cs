// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.ProRes;

/// <summary>A Golomb-Rice/exponential-Golomb codebook from SMPTE RDD 36 §7.1.1.1.</summary>
/// <param name="LastRiceQuotient">The last quotient assigned to the Rice code, or -1 for a pure exponential-Golomb code.</param>
/// <param name="RiceOrder">The number of Rice suffix bits.</param>
/// <param name="ExponentialOrder">The exponential-Golomb order.</param>
internal readonly record struct ProResGolombCode(int LastRiceQuotient, int RiceOrder, int ExponentialOrder)
{
    /// <summary>Creates a codebook with no Rice prefix region.</summary>
    /// <param name="order">The exponential-Golomb order.</param>
    /// <returns>The codebook for this order.</returns>
    internal static ProResGolombCode Exponential(int order) => new(-1, 0, order);

    /// <summary>Writes a nonnegative codebook symbol.</summary>
    /// <param name="writer">The component bitstream.</param>
    /// <param name="symbol">The nonnegative symbol.</param>
    internal void Write(scoped ref MostSignificantBitWriter writer, uint symbol)
    {
        var escapePrefix = LastRiceQuotient + 1;
        var riceSymbols = (uint)escapePrefix << RiceOrder;
        if (symbol < riceSymbols)
        {
            var baseCode = 1U << RiceOrder;
            writer.Write(baseCode | (symbol & (baseCode - 1)), ((int)(symbol >> RiceOrder)) + 1 + RiceOrder);
            return;
        }

        var code = symbol - riceSymbols + (1U << ExponentialOrder);
        var suffixBits = BitOperations.Log2(code);
        var zeroBits = suffixBits - ExponentialOrder + escapePrefix;
        var length = zeroBits + suffixBits + 1;
        const int WordBits = 32;
        if (length > WordBits)
        {
            writer.WriteZeros(length - WordBits);
            length = WordBits;
        }

        writer.Write(code, length);
    }
}
