// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks how the GIF block reader treats extensions before the first image and streams without an image.</summary>
public sealed class GifBlocksTests
{
    /// <summary>The logical screen and palette of a one-pixel GIF.</summary>
    private const string Screen = "47494638396101000100800000" + "1A2B3C" + "FEDCBA";

    /// <summary>The image descriptor, empty image data and trailer that draw palette entry zero.</summary>
    private const string Image = "2C00000000010001000002024401003B";

    /// <summary>Ignores extensions that do not declare transparency when importing for a PDF.</summary>
    /// <param name="extension">The extension blocks placed before the image.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("21FE015A00")]
    [Arguments("21F90400000000" + "00")]
    [Arguments("21F90100" + "00")]
    public async Task OpenFirstImage_ImportExtensionWithoutTransparency_KeepsPixelOpaque(string extension, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString($"{Screen}{extension}{Image}");
        var raster = GifImages.OpenFirstImage(source, GifFirstImageReadMode.PdfCompatible, cancellationToken);
        var output = new byte[ImageSize.PixelBytes];
        raster.DecodeBlueGreenRedAlpha32(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("3C2B1AFF");
    }

    /// <summary>Rejects a stream that reaches its trailer before any image.</summary>
    /// <param name="mode">The import rules.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(GifFirstImageReadMode.Strict)]
    [Arguments(GifFirstImageReadMode.PdfCompatible)]
    public async Task OpenFirstImage_NoImage_Throws(GifFirstImageReadMode mode, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString($"{Screen}3B");
        await Assert.That(() => GifImages.OpenFirstImage(source, mode, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects frame lookups beyond the frames of a stream that has none.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AnimationLookups_StreamWithoutImages_Throw(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString($"{Screen}3B");
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => GifAnimation.GetFrameDelayCentiseconds(source, 0, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => GifAnimation.DecodeFrame(source, 0, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }
}
