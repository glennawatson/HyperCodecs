// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Pict;

namespace HyperCodecs.Tests.Pict;

/// <summary>Checks the interleaving of component planes.</summary>
public sealed class PictPixelPlanesTests
{
    /// <summary>The number of samples: one vector and a scalar tail.</summary>
    private const int Samples = 0x14;

    /// <summary>Interleaves planes with and without alpha, with and without vectors.</summary>
    /// <param name="vectorized">Whether to interleave sixteen samples at a time.</param>
    /// <param name="withAlpha">Whether an alpha plane is given.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task Copy_Planes_InterleavesRedGreenBlueAlpha(bool vectorized, bool withAlpha)
    {
        var red = Plane(0x03, 0);
        var green = Plane(0x05, 1);
        var blue = Plane(0x07, 0x02);
        var alpha = Plane(0x0B, 0x03);
        var destination = new byte[Samples * ImageSize.PixelBytes];
        PictPixelPlanes.Copy(red, green, blue, withAlpha ? alpha : [], destination, vectorized);

        for (var index = 0; index < Samples; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            await Assert.That(destination[offset]).IsEqualTo(red[index]);
            await Assert.That(destination[offset + 1]).IsEqualTo(green[index]);
            await Assert.That(destination[offset + 0x02]).IsEqualTo(blue[index]);
            await Assert.That(destination[offset + 0x03]).IsEqualTo(withAlpha ? alpha[index] : byte.MaxValue);
        }
    }

    /// <summary>Uses the hardware choice when no choice is given.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_DefaultChoice_MatchesTheScalarResult()
    {
        var red = Plane(0x03, 0);
        var green = Plane(0x05, 1);
        var blue = Plane(0x07, 0x02);
        var expected = new byte[Samples * ImageSize.PixelBytes];
        var actual = new byte[Samples * ImageSize.PixelBytes];
        PictPixelPlanes.Copy(red, green, blue, [], expected, false);
        PictPixelPlanes.Copy(red, green, blue, [], actual);

        await Assert.That(actual).IsEquivalentTo(expected);
    }

    /// <summary>Builds a plane of distinct sample values.</summary>
    /// <param name="step">The increase per sample.</param>
    /// <param name="start">The first value.</param>
    /// <returns>The samples.</returns>
    private static byte[] Plane(int step, int start)
    {
        var bytes = new byte[Samples];
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)((index * step) + start);
        }

        return bytes;
    }
}
