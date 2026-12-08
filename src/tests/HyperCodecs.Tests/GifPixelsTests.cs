// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks how PDF-compatible imports clip images that are wider than the logical screen or have no width.</summary>
public sealed class GifPixelsTests
{
    /// <summary>A two by two screen with four colours and an image that is four pixels wide, so two columns are clipped from each row.</summary>
    private const string WideImage = "474946383961" + "0200" + "0200" + "810000" + "1A2B3C" + "FEDCBA" + "010203" + "040506"
        + "2C" + "0000" + "0000" + "0400" + "0200" + "00" + "02" + "03" + "846F05" + "00" + "3B";

    /// <summary>A one by one screen with an image that has no width.</summary>
    private const string EmptyImage = "474946383961" + "0100" + "0100" + "800000" + "1A2B3C" + "FEDCBA"
        + "2C" + "0000" + "0000" + "0000" + "0100" + "00" + "02" + "02" + "4401" + "00" + "3B";

    /// <summary>Skips the columns beyond the screen when one dictionary string crosses a row boundary.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ImageWiderThanScreen_SkipsClippedColumns(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(WideImage);
        var raster = GifImages.OpenFirstImage(source, GifFirstImageReadMode.PdfCompatible, cancellationToken);
        var output = new byte[raster.Size.RedGreenBlueAlphaByteCount];
        raster.DecodeBlueGreenRedAlpha32(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("3C2B1AFF3C2B1AFF3C2B1AFF3C2B1AFF");
    }

    /// <summary>Reads an image without width as an empty rectangle.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ImageWithoutWidth_LeavesScreenTransparent(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(EmptyImage);
        var raster = GifImages.OpenFirstImage(source, GifFirstImageReadMode.PdfCompatible, cancellationToken);
        var output = new byte[raster.Size.RedGreenBlueAlphaByteCount];
        raster.DecodeBlueGreenRedAlpha32(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("00000000");
    }
}
