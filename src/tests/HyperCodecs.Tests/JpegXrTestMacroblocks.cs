// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Writes hand-built JPEG XR macroblocks for the first adaptive model state.</summary>
internal static class JpegXrTestMacroblocks
{
    /// <summary>The refinement width of a fresh model.</summary>
    internal const int InitialBits = 8;

    /// <summary>The escape length field that stands for lengths of 19 and above.</summary>
    internal const uint SaturatedLength = 15;

    /// <summary>The first extension that selects the longest lengths.</summary>
    internal const uint SaturatedExtension = 3;

    /// <summary>The presence symbol of a macroblock whose only entropy-coded level is luma.</summary>
    private const int LumaOnlyPresence = 4;

    /// <summary>The width of the escape length field.</summary>
    private const int EscapeLengthBits = 4;

    /// <summary>The width of the first escape extension.</summary>
    private const int FirstExtensionBits = 2;

    /// <summary>The width of the second escape extension.</summary>
    private const int SecondExtensionBits = 3;

    /// <summary>Writes a luma-only macroblock with an escaped level and zero chroma.</summary>
    /// <param name="length">The first length field.</param>
    /// <param name="extension">The first extension.</param>
    /// <param name="width">The number of magnitude bits.</param>
    /// <param name="second">Whether the second extension is present.</param>
    /// <param name="negative">Whether the luma residual is negative.</param>
    /// <returns>The macroblock bits.</returns>
    internal static MostSignificantBitSequence LumaEscape(uint length, uint extension, int width, bool second, bool negative)
    {
        var bits = new MostSignificantBitSequence()
            .Write(JpegXrAverageCodebook.PresenceCodes[LumaOnlyPresence], JpegXrAverageCodebook.PresenceLengths[LumaOnlyPresence])
            .Write(JpegXrAverageCodebook.LevelCodes0[JpegXrAverageCodebook.LevelBase.Length], JpegXrAverageCodebook.LevelLengths0[JpegXrAverageCodebook.LevelBase.Length])
            .Write(length, EscapeLengthBits);
        if (length == SaturatedLength)
        {
            _ = bits.Write(extension, FirstExtensionBits);
        }

        if (second)
        {
            _ = bits.Write(0, SecondExtensionBits);
        }

        return bits.Write(0, width).Write(0, InitialBits).Write(negative ? 1U : 0U, 1).Write(0, InitialBits).Write(0, InitialBits);
    }
}
