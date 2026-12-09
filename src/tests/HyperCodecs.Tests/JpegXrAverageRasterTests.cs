// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XR macroblock raster loop on very wide and truncated tiles.</summary>
public sealed class JpegXrAverageRasterTests
{
    /// <summary>The width and height of a macroblock.</summary>
    private const int Edge = 16;

    /// <summary>The number of distinct colors in the wide image.</summary>
    private const int ColourPeriod = 3;

    /// <summary>The width of an image that needs more than sixty-four macroblock columns.</summary>
    private const int WideWidth = 1040;

    /// <summary>The height of the wide image.</summary>
    private const int WideHeight = 16;

    /// <summary>The bytes of the header and tile start code, with no macroblock data after them.</summary>
    private const int HeaderOnlyBytes = JpegXrTestImages.ShortHeaderBytes + JpegXrTestImages.TileHeaderBytes;

    /// <summary>The colors of the wide image's macroblocks.</summary>
    private static readonly byte[] WideColours = [200, 60, 30, 20, 220, 90, 128, 128, 128];

    /// <summary>The color of the truncated image.</summary>
    private static readonly byte[] OneColour = [200, 60, 30];

    /// <summary>Decodes an image that needs a rented predictor row.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_MoreThanSixtyFourColumns_MatchesTheEncodedColours()
    {
        var size = new ImageSize(WideWidth, WideHeight);
        var file = JpegXrTestImages.Encode(size, WideColours);
        var decoded = JpegXrTestImages.Decode(file, size);
        var firstColumn = decoded.AsSpan(0, ImageSize.PixelBytes);
        var fourthColumn = decoded.AsSpan(ColourPeriod * Edge * ImageSize.PixelBytes, ImageSize.PixelBytes);
        await Assert.That(firstColumn.SequenceEqual(fourthColumn)).IsTrue();
        await Assert.That(decoded[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects a tile with no macroblock bits.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_TileWithoutMacroblockData_ThrowsInvalidData()
    {
        var size = new ImageSize(Edge, Edge);
        var file = JpegXrTestImages.Encode(size, OneColour);
        var raw = file.AsMemory(JpegXrTestImages.CodestreamOffset(file), HeaderOnlyBytes);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(raw, output, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
