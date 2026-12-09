// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;
using TUnit.Assertions.Enums;

namespace HyperCodecs.Tests;

/// <summary>Checks the Sun rasterfile implementation through the still-image entry point.</summary>
public sealed class SunRasterImageTests
{
    /// <summary>The width of the independently encoded files, with padding at the end of each row.</summary>
    private const int FixtureWidth = 129;

    /// <summary>The height of the independently encoded files.</summary>
    private const int FixtureHeight = 73;

    /// <summary>The Sun rasterfile header length.</summary>
    private const int HeaderLength = 32;

    /// <summary>A two-row, three-column grayscale header with byte encoding.</summary>
    private const string ByteEncodedHeader = "59A66A95000000030000000200000008";

    /// <summary>Compares decoded pixels with FFmpeg's RGBA8 output for independent encoders.</summary>
    /// <param name="file">The filename of the input rasterfile.</param>
    /// <param name="cancellationToken">Cancels fixture reading and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("image-sun-bgr.ras")]
    [Arguments("image-sun-rgb.ras")]
    [Arguments("image-sun-indexed-rle.ras")]
    public async Task Decode_IndependentFixture_MatchesReference(string file, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", file);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var checksum = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source.AsSpan(0, HeaderLength), cancellationToken);
        var expected = new ImageSize(FixtureWidth, FixtureHeight);
        var pixels = new byte[expected.RedGreenBlueAlphaByteCount];
        var actual = ImageDecoders.Decode(source, pixels, cancellationToken);

        await Assert.That(size).IsEqualTo(expected);
        await Assert.That(actual).IsEqualTo(expected);
        await Assert.That(Convert.ToHexString(SHA256.HashData(pixels))).IsEqualTo(checksum.Trim());
    }

    /// <summary>Expands literal 0x80 and a run that crosses padding and a row boundary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ByteRunCrossesRow_SkipsPadding()
    {
        var source = Convert.FromHexString($"{ByteEncodedHeader}000000070000000200000000000000008000008004207F");
        var expected = Convert.FromHexString("808080FF000000FF202020FF202020FF202020FF202020FF");
        var pixels = new byte[expected.Length];

        _ = ImageDecoders.Decode(source, pixels, CancellationToken.None);

        await Assert.That(pixels).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Rejects a truncated escape or run, a run that overflows the image, and excess encoded data.</summary>
    /// <param name="length">The encoded length field.</param>
    /// <param name="payload">The malformed byte encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00000001", "80")]
    [Arguments("00000002", "8007")]
    [Arguments("00000003", "800820")]
    [Arguments("00000004", "80072020")]
    public async Task Decode_InvalidByteEncoding_Throws(string length, string payload)
    {
        var source = Convert.FromHexString($"{ByteEncodedHeader}{length}000000020000000000000000{payload}");
        var size = ImageDecoders.GetSize(source, CancellationToken.None);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(() => ImageDecoders.Decode(source, pixels, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes a legacy zero-length header with a black bit and white fill.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OldMonochrome_UsesWhiteForZero()
    {
        var source = Convert.FromHexString("59A66A950000000300000002000000010000000000000000000000000000000080FF60FF");
        const string Black = "000000FF";
        const string White = "FFFFFFFF";
        var expected = Convert.FromHexString(Black + White + White + White + Black + Black);
        var pixels = new byte[expected.Length];

        _ = ImageDecoders.Decode(source, pixels, CancellationToken.None);

        await Assert.That(pixels).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Decodes both orders of a 32-bit RGB layout without treating the spare byte as alpha.</summary>
    /// <param name="type">The uncompressed raster type.</param>
    /// <param name="redGreenBlueAlpha">The expected RGBA8 pixel.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00000001", "302010FF")]
    [Arguments("00000003", "102030FF")]
    public async Task Decode_PaddedTrueColor_IgnoresLeadingByte(string type, string redGreenBlueAlpha)
    {
        var source = Convert.FromHexString($"59A66A9500000001000000010000002000000004{type}0000000000000000AA102030");
        var expected = Convert.FromHexString(redGreenBlueAlpha);
        var pixels = new byte[expected.Length];

        _ = ImageDecoders.Decode(source, pixels, CancellationToken.None);

        await Assert.That(pixels).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Reads high nibble first, ignores the last unused low nibble, and rejects invalid palette indices.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NibbleIndices_UsesOnlyVisiblePixels()
    {
        var source = Convert.FromHexString("59A66A9500000003000000010000000400000002000000010000000100000009102030405060708090021F");
        var expected = Convert.FromHexString("104070FF306090FF205080FF");
        var pixels = new byte[expected.Length];

        _ = ImageDecoders.Decode(source, pixels, CancellationToken.None);
        await Assert.That(pixels).IsEquivalentTo(expected, CollectionOrdering.Matching);

        source[^1] = 0xFF;
        await Assert.That(() => ImageDecoders.Decode(source, pixels, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
