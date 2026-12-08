// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Pict;

namespace HyperCodecs.Tests.Pict;

/// <summary>Checks the separation of packed pixels into planes.</summary>
public sealed class PictEncoderPlanesTests
{
    /// <summary>The number of samples: one vector and a scalar tail.</summary>
    private const int Samples = 0x14;

    /// <summary>Separates packed pixels into planes, with and without vectors.</summary>
    /// <param name="vectorized">Whether to separate sixteen samples at a time.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Split_Pixels_SeparatesRedGreenBlue(bool vectorized)
    {
        var source = Pixels();
        var red = new byte[Samples];
        var green = new byte[Samples];
        var blue = new byte[Samples];
        PictEncoderPlanes.Split(source, red, green, blue, vectorized);

        for (var index = 0; index < Samples; index++)
        {
            await Assert.That(red[index]).IsEqualTo(source[index * ImageSize.PixelBytes]);
            await Assert.That(green[index]).IsEqualTo(source[(index * ImageSize.PixelBytes) + 1]);
            await Assert.That(blue[index]).IsEqualTo(source[(index * ImageSize.PixelBytes) + 0x02]);
        }
    }

    /// <summary>Uses the hardware choice when no choice is given.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Split_DefaultChoice_MatchesTheScalarResult()
    {
        var source = Pixels();
        var expected = new byte[Samples * 0x03];
        var actual = new byte[Samples * 0x03];
        PictEncoderPlanes.Split(source, expected.AsSpan(0, Samples), expected.AsSpan(Samples, Samples), expected.AsSpan(Samples * 0x02, Samples), false);
        PictEncoderPlanes.Split(source, actual.AsSpan(0, Samples), actual.AsSpan(Samples, Samples), actual.AsSpan(Samples * 0x02, Samples));

        await Assert.That(actual).IsEquivalentTo(expected);
    }

    /// <summary>Builds packed pixels of distinct byte values.</summary>
    /// <returns>The pixels.</returns>
    private static byte[] Pixels()
    {
        var bytes = new byte[Samples * ImageSize.PixelBytes];
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)((index * 0x0D) + 0x05);
        }

        return bytes;
    }
}
