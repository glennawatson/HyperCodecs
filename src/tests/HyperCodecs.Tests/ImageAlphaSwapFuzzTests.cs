// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks premultiplying with the red and blue bytes swapped against premultiplying and then swapping.</summary>
public sealed class ImageAlphaSwapFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 400;

    /// <summary>The longest generated row in pixels, long enough to cross several 256-bit vectors and leave a tail.</summary>
    private const int PixelLimit = 70;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of the third colour byte.</summary>
    private const int ThirdIndex = 2;

    /// <summary>The index of the alpha byte.</summary>
    private const int AlphaIndex = 3;

    /// <summary>One in this many pixels is forced opaque, so rows mix the opaque fast path with the general one.</summary>
    private const int OpaqueShare = 3;

    /// <summary>Half-opaque orange (255, 165, 0) premultiplied and written blue first.</summary>
    private static readonly byte[] HalfOrangeSwapped = [0, 0x53, 0x80, 0x80];

    /// <summary>Checks every vector width, into a new buffer and in place, gives the premultiplied row with red and blue swapped.</summary>
    [Test]
    public void PremultiplySwapRedBlue_GeneratedRows_MatchPremultiplyThenSwap() =>
        Gen.Select(Gen.Int[1, PixelLimit], Gen.Int, Row).Sample(Matches, seed: "6vBr3Sy0gT8h", iter: Cases, threads: 1);

    /// <summary>Checks the public method converts a known pixel and its alpha stays put.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PremultiplySwapRedBlue_HalfOrange_GivesPremultipliedBlueGreenRedAlpha()
    {
        const byte Half = 0x80;
        const byte Orange = 0xA5;
        byte[] pixels = [byte.MaxValue, Orange, 0, Half];
        ImageAlpha.PremultiplySwapRedBlue(pixels, pixels);
        await Assert.That(pixels).IsEquivalentTo(HalfOrangeSwapped);
    }

    /// <summary>Checks a destination of a different length is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PremultiplySwapRedBlue_ShortDestination_Throws() =>
        await Assert.That(static () => ImageAlpha.PremultiplySwapRedBlue(new byte[PixelBytes], new byte[AlphaIndex])).Throws<ArgumentException>();

    /// <summary>Makes a row of random pixels, a third of them opaque.</summary>
    /// <param name="length">The pixels.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>The row.</returns>
    private static byte[] Row(int length, int seed)
    {
        var random = new SeededRandom(seed);
        var row = new byte[length * PixelBytes];
        random.NextBytes(row);
        for (var alpha = AlphaIndex; alpha < row.Length; alpha += PixelBytes)
        {
            if (random.Next(OpaqueShare) == 0)
            {
                row[alpha] = byte.MaxValue;
            }
        }

        return row;
    }

    /// <summary>Converts a row each way and compares.</summary>
    /// <param name="row">The straight row.</param>
    /// <returns>Whether every width and the in-place call match the reference.</returns>
    private static bool Matches(byte[] row)
    {
        var expected = new byte[row.Length];
        PremultipliedAlpha.Premultiply(row, expected, wide: false, narrow: false);
        for (var at = 0; at < expected.Length; at += PixelBytes)
        {
            (expected[at], expected[at + ThirdIndex]) = (expected[at + ThirdIndex], expected[at]);
        }

        return Width(row, expected, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated)
            && Width(row, expected, wide: false, Vector128.IsHardwareAccelerated)
            && Width(row, expected, wide: false, narrow: false)
            && InPlace(row, expected);
    }

    /// <summary>Converts into a new buffer with one choice of widths.</summary>
    /// <param name="row">The straight row.</param>
    /// <param name="expected">The expected result.</param>
    /// <param name="wide">Whether 256-bit vectors are used.</param>
    /// <param name="narrow">Whether 128-bit vectors are used.</param>
    /// <returns>Whether it matches.</returns>
    private static bool Width(byte[] row, byte[] expected, bool wide, bool narrow)
    {
        var output = new byte[row.Length];
        PremultipliedAlpha.Premultiply<SwappedRedBlue>(row, output, wide, narrow);
        return output.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Converts a copy of the row in place through the public method.</summary>
    /// <param name="row">The straight row.</param>
    /// <param name="expected">The expected result.</param>
    /// <returns>Whether it matches.</returns>
    private static bool InPlace(byte[] row, byte[] expected)
    {
        var copy = row.ToArray();
        ImageAlpha.PremultiplySwapRedBlue(copy, copy);
        return copy.AsSpan().SequenceEqual(expected);
    }
}
