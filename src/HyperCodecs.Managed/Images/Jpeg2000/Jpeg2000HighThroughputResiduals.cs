// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes interleaved quad-pair exponent residuals in T.814 7.3.6 and Table 3.</summary>
internal static class Jpeg2000HighThroughputResiduals
{
    /// <summary>The first prefix with a suffix field.</summary>
    private const int WithSuffix = 3;

    /// <summary>The prefix covering the extended range.</summary>
    private const int LongPrefix = 5;

    /// <summary>The first suffix followed by an extension.</summary>
    private const int ExtendedSuffix = 28;

    /// <summary>The first-row pair bias when both residuals exceed two.</summary>
    private const int PairBias = 2;

    /// <summary>Decodes the two residuals in prefix, suffix and extension order.</summary>
    /// <param name="initial">Whether these quads are in the first quad row.</param>
    /// <param name="first">Whether the first quad has a positive residual.</param>
    /// <param name="second">Whether the second quad has a positive residual.</param>
    /// <param name="adaptiveRunLength">The zero-context run decoder.</param>
    /// <param name="variableLengthCode">The backward variable-length stream.</param>
    /// <returns>The independent residual for each quad.</returns>
    internal static Jpeg2000HighThroughputResidualsPair Read(
        bool initial,
        bool first,
        bool second,
        scoped ref Jpeg2000HighThroughputAdaptiveRunLengthSymbols adaptiveRunLength,
        scoped ref Jpeg2000HighThroughputBackwardBits variableLengthCode)
    {
        var joint = initial && first && second;
        var bias = joint && adaptiveRunLength.Read() ? PairBias : 0;
        var prefix = first ? ReadPrefix(ref variableLengthCode) : 0;
        var other = ReadSecondPrefix(second, joint && bias == 0 && prefix >= WithSuffix, ref variableLengthCode);
        var suffix = ReadSuffix(prefix, ref variableLengthCode);
        var otherSuffix = ReadSuffix(other, ref variableLengthCode);
        return new(prefix + suffix + ReadExtension(suffix, ref variableLengthCode) + bias, other + otherSuffix + ReadExtension(otherSuffix, ref variableLengthCode) + bias);
    }

    /// <summary>Parses the little-endian codewords for residual prefix values 1, 2, 3 and 5.</summary>
    /// <param name="bits">The backward context bit-stream.</param>
    /// <returns>The nonzero decoded prefix value.</returns>
    private static int ReadPrefix(scoped ref Jpeg2000HighThroughputBackwardBits bits)
    {
        var length = Math.Min(WithSuffix, System.Numerics.BitOperations.TrailingZeroCount(bits.Peek(WithSuffix)) + 1);
        return bits.Read(length) == 0 ? LongPrefix : length;
    }

    /// <summary>Reads the shortened second prefix for the asymmetric first-row pair case.</summary>
    /// <param name="present">Whether the second residual is positive.</param>
    /// <param name="shortened">Whether its prefix is encoded by just one bit.</param>
    /// <param name="bits">The backward context bit-stream.</param>
    /// <returns>The second prefix, or zero.</returns>
    private static int ReadSecondPrefix(bool present, bool shortened, scoped ref Jpeg2000HighThroughputBackwardBits bits)
    {
        if (!present)
        {
            return 0;
        }

        return shortened ? (int)bits.Read(1) + 1 : ReadPrefix(ref bits);
    }

    /// <summary>Reads the suffix of a positive residual.</summary>
    /// <param name="prefix">The decoded prefix, or zero for an absent residual.</param>
    /// <param name="bits">The backward context bit-stream.</param>
    /// <returns>The value following the prefix.</returns>
    private static int ReadSuffix(int prefix, scoped ref Jpeg2000HighThroughputBackwardBits bits) => prefix switch
    {
        WithSuffix => (int)bits.Read(1),
        LongPrefix => (int)bits.Read(LongPrefix),
        _ => 0,
    };

    /// <summary>Reads a four-bit extension after the reserved upper range of suffixes.</summary>
    /// <param name="suffix">The suffix value.</param>
    /// <param name="bits">The backward context bit-stream.</param>
    /// <returns>The extension contribution to the exponent bound.</returns>
    private static int ReadExtension(int suffix, scoped ref Jpeg2000HighThroughputBackwardBits bits)
    {
        const int ExtensionBits = 4;
        return suffix >= ExtendedSuffix ? ExtensionBits * (int)bits.Read(ExtensionBits) : 0;
    }
}
