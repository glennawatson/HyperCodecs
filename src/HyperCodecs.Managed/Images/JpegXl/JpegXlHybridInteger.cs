// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Combines a JPEG XL entropy token with raw low-order bits.</summary>
/// <param name="Split">The exponent of the first token that uses additional bits.</param>
/// <param name="High">The number of high bits conveyed by the token.</param>
/// <param name="Low">The number of low bits conveyed by the token.</param>
internal readonly record struct JpegXlHybridInteger(int Split, int High, int Low)
{
    /// <summary>Reads a hybrid integer configuration under ISO/IEC 18181-1:2024 clause C.2.3.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="alphabetLog">The base-two logarithm of the token alphabet limit.</param>
    /// <returns>The integer configuration.</returns>
    /// <exception cref="InvalidDataException">The split and token bit widths are inconsistent.</exception>
    internal static JpegXlHybridInteger Read(ref JpegXlBits bits, int alphabetLog)
    {
        var split = ReadField(ref bits, alphabetLog);
        if (split == alphabetLog)
        {
            return new(split, 0, 0);
        }

        var high = ReadField(ref bits, split);
        if (split > alphabetLog || high > split)
        {
            throw new InvalidDataException("Invalid JPEG XL hybrid integer configuration.");
        }

        var low = ReadField(ref bits, split - high);
        if (high + low > split)
        {
            throw new InvalidDataException("Invalid JPEG XL hybrid integer field widths.");
        }

        return new(split, high, low);
    }

    /// <summary>Unpacks the sign from a signed field coded as an unsigned integer.</summary>
    /// <param name="value">The sign-folded value.</param>
    /// <returns>The signed integer.</returns>
    internal static int Signed(uint value) => (int)(value >> 1) ^ -(int)(value & 1);

    /// <summary>Reconstructs a hybrid integer from the token and bits in ISO/IEC 18181-1:2024 clause C.3.3.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="token">The decoded token.</param>
    /// <returns>The reconstructed value.</returns>
    /// <exception cref="InvalidDataException">The hybrid value exceeds the permitted range.</exception>
    internal uint Expand(ref JpegXlBits bits, int token)
    {
        var threshold = 1 << Split;
        if (token < threshold)
        {
            return (uint)token;
        }

        var encoded = High + Low;
        var count = Split - encoded + ((token - threshold) >> encoded);
        const int MaximumExponent = 31;
        if (count + encoded > MaximumExponent)
        {
            throw new InvalidDataException("JPEG XL hybrid integer overflows its value range.");
        }

        var top = (1U << High) | ((uint)(token >> Low) & ((1U << High) - 1));
        var bottom = (uint)token & ((1U << Low) - 1);
        return (((top << count) | bits.Read(count)) << Low) | bottom;
    }

    /// <summary>Reads a field wide enough to represent the stated maximum.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="maximum">The maximum representable field value.</param>
    /// <returns>The encoded field value.</returns>
    private static int ReadField(ref JpegXlBits bits, int maximum) =>
        maximum == 0 ? 0 : (int)bits.Read(BitOperations.Log2((uint)maximum) + 1);
}
