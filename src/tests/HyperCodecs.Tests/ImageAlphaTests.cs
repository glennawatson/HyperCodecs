// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks converting caller buffers between straight and premultiplied alpha.</summary>
public sealed class ImageAlphaTests
{
    /// <summary>Checks half-transparent white premultiplies to half grey and back.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Premultiply_HalfWhite_RoundTrips()
    {
        var pixels = Convert.FromHexString("FFFFFF80");
        ImageAlpha.Premultiply(pixels, pixels);
        var premultiplied = Convert.ToHexString(pixels);
        ImageAlpha.Unpremultiply(pixels, pixels);
        await Assert.That(premultiplied).IsEqualTo("80808080");
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("FFFFFF80");
    }

    /// <summary>Checks a part pixel is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Premultiply_PartPixel_Throws() =>
        await Assert.That(static () => ImageAlpha.Premultiply(new byte[3], new byte[3])).Throws<ArgumentException>();

    /// <summary>Checks a destination of another length is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Unpremultiply_ShortDestination_Throws() =>
        await Assert.That(static () => ImageAlpha.Unpremultiply(new byte[8], new byte[4])).Throws<ArgumentException>();
}
