// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks the alpha conversions on generated rows of every length.</summary>
public sealed class ImageFrameFuzzTests
{
    /// <summary>The generated cases per property.</summary>
    private const int Cases = 400;

    /// <summary>The longest generated row in pixels, long enough to cross several 256-bit vectors and leave a tail.</summary>
    private const int PixelLimit = 70;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of the alpha byte.</summary>
    private const int AlphaIndex = 3;

    /// <summary>One in this many pixels is forced opaque, so rows mix the opaque fast path with the general one.</summary>
    private const int OpaqueShare = 3;

    /// <summary>Checks every vector width converts a generated row to the same bytes as the scalar code.</summary>
    [Test]
    public void Conversions_GeneratedRows_MatchTheScalarCode() =>
        Rows().Sample(CheckWidths, seed: "4tZp1Qw8eR6f", iter: Cases, threads: 1);

    /// <summary>Checks a premultiplied row survives a trip through straight alpha unchanged.</summary>
    [Test]
    public void Unpremultiply_ThenPremultiply_GivesThePremultipliedRowBack() =>
        Rows().Sample(CheckRoundTrip, seed: "5uAq2Rx9fS7g", iter: Cases, threads: 1);

    /// <summary>Generates rows of random pixels, a third of them opaque.</summary>
    /// <returns>The row generator.</returns>
    private static Gen<byte[]> Rows() =>
        Gen.Select(Gen.Int[1, PixelLimit], Gen.Int, static (length, seed) =>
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
        });

    /// <summary>Converts a row with each vector width and requires the scalar result from all of them.</summary>
    /// <param name="row">The row.</param>
    /// <returns>Whether every width matches the scalar code.</returns>
    private static bool CheckWidths(byte[] row)
    {
        var scalarPremultiplied = new byte[row.Length];
        var scalarStraight = new byte[row.Length];
        PremultipliedAlpha.Premultiply(row, scalarPremultiplied, wide: false, narrow: false);
        PremultipliedAlpha.Unpremultiply(row, scalarStraight, wide: false, narrow: false);
        return CheckWidth(row, scalarPremultiplied, scalarStraight, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated)
            && CheckWidth(row, scalarPremultiplied, scalarStraight, wide: false, Vector128.IsHardwareAccelerated);
    }

    /// <summary>Converts a row with one choice of widths and requires the scalar result.</summary>
    /// <param name="row">The row.</param>
    /// <param name="premultiplied">The scalar premultiplied row.</param>
    /// <param name="straight">The scalar straight row.</param>
    /// <param name="wide">Whether 256-bit vectors are used.</param>
    /// <param name="narrow">Whether 128-bit vectors are used.</param>
    /// <returns>Whether both conversions match the scalar code.</returns>
    private static bool CheckWidth(byte[] row, byte[] premultiplied, byte[] straight, bool wide, bool narrow)
    {
        var output = new byte[row.Length];
        PremultipliedAlpha.Premultiply(row, output, wide, narrow);
        if (!output.AsSpan().SequenceEqual(premultiplied))
        {
            return false;
        }

        PremultipliedAlpha.Unpremultiply(row, output, wide, narrow);
        return output.AsSpan().SequenceEqual(straight);
    }

    /// <summary>Premultiplies a row, unpremultiplies it, premultiplies again and requires the first result.</summary>
    /// <param name="row">The straight row.</param>
    /// <returns>Whether the premultiplied row came back unchanged.</returns>
    /// <remarks>The straight value is within half a step of the exact quotient, so its product with alpha is within alpha / 510 of the premultiplied value and rounds back to it.</remarks>
    private static bool CheckRoundTrip(byte[] row)
    {
        var premultiplied = new byte[row.Length];
        var straight = new byte[row.Length];
        var again = new byte[row.Length];
        PremultipliedAlpha.Premultiply(row, premultiplied);
        PremultipliedAlpha.Unpremultiply(premultiplied, straight);
        PremultipliedAlpha.Premultiply(straight, again);
        return again.AsSpan().SequenceEqual(premultiplied);
    }
}
