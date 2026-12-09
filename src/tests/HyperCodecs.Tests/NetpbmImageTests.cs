// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Verifies the Netpbm still-image entry points.</summary>
public sealed class NetpbmImageTests
{
    /// <summary>Compares the first image with RGBA8 pixels from ImageMagick.</summary>
    /// <param name="name">The independently encoded Netpbm fixture.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("image-netpbm-p1.pbm")]
    [Arguments("image-netpbm-p2.pgm")]
    [Arguments("image-netpbm-p3.ppm")]
    [Arguments("image-netpbm-p4.pbm")]
    [Arguments("image-netpbm-p5.pgm")]
    [Arguments("image-netpbm-p6.ppm")]
    [Arguments("image-netpbm-p7.pam")]
    public async Task Decode_ReferenceFixture_MatchesChecksum(string name, CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 2;
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Width, Height));
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(pixels))).IsEqualTo(expected.Trim());
    }

    /// <summary>Verifies zero and one remain distinct pixels when written without spaces.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PlainPbmWithoutPixelSeparators_PreservesPbmPolarity(CancellationToken cancellationToken)
    {
        const int Width = 2;
        var source = "P1\n# packed text\n2 1\n10\n"u8.ToArray();
        byte[] expected = [0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        var pixels = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies each PBM row starts at the next byte even when a row only uses one bit.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PackedPbmRowContainsPadding_StartsEachRowOnByteBoundary(CancellationToken cancellationToken)
    {
        const int Height = 2;
        byte[] source = [.."P4\n1 2\n"u8, 0x7F, 0x80];
        byte[] expected = [0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0xFF];
        var pixels = new byte[new ImageSize(1, Height).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies raster bytes that resemble header syntax are never skipped.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RawPpmStartsWithWhitespaceAndCommentMarker_PreservesSamples(CancellationToken cancellationToken)
    {
        byte[] source = [.."P6\n1 1\n255# trailing header comment\n"u8, (byte)'\n', (byte)'#', (byte)' '];
        byte[] expected = [(byte)'\n', (byte)'#', (byte)' ', byte.MaxValue];
        var pixels = new byte[new ImageSize(1, 1).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies PAM samples are big endian and opacity does not premultiply brightness.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_GrayscaleAlphaPamWithExtraPlane_PreservesStraightAlpha(CancellationToken cancellationToken)
    {
        byte[] source = [.."P7\r\n# test\r\nDEPTH 3\r\nHEIGHT 1\r\nWIDTH 1\r\nMAXVAL 1000\r\nTUPLTYPE GRAYSCALE_ALPHA\r\nENDHDR\r\n"u8, 0x01, 0xF4, 0, 0, 0, 0];
        byte[] expected = [0x80, 0x80, 0x80, 0];
        var pixels = new byte[new ImageSize(1, 1).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies a raw stream can contain another image immediately after the first.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ConcatenatedRawImages_WritesOnlyFirstImage(CancellationToken cancellationToken)
    {
        byte[] source = [.."P5\n1 1\n1\n"u8, 1, .."P5\n1 1\n1\n"u8, 0];
        byte[] expected = [0xFF, 0xFF, 0xFF, 0xFF, 0x12];
        var pixels = new byte[expected.Length];
        pixels[^1] = expected[^1];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies malformed and truncated Netpbm data reports an image format error.</summary>
    /// <param name="text">The malformed source bytes expressed as ASCII.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("P1\n1 1\n2")]
    [Arguments("P2\n1 1\n5\n6")]
    [Arguments("P3\n1 1\n255\n0 0")]
    [Arguments("P4\n1 1\n")]
    [Arguments("P5\n1 1\n1\nA")]
    [Arguments("P5\n1 1\n65536\n")]
    [Arguments("P6\n2147483648 1\n255\n")]
    [Arguments("P6\n2147483647 1\n255\n")]
    [Arguments("P6\n1 1\n255\nAB")]
    [Arguments("P7\nWIDTH 1\nWIDTH 1\nHEIGHT 1\nMAXVAL 255\nDEPTH 3\nENDHDR\nABC")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nMAXVAL 255\nDEPTH 1\nTUPLTYPE RGB\nENDHDR\nA")]
    [Arguments("P7\nWIDTH 1\nHEIGHT 1\nMAXVAL 255\nDEPTH 1\n")]
    public async Task Decode_InvalidSource_ThrowsInvalidData(string text, CancellationToken cancellationToken)
    {
        var source = Encoding.ASCII.GetBytes(text);
        var pixels = new byte[new ImageSize(1, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Verifies an arbitrary data PAM can be sized without promising a visual interpretation.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnknownPamTuple_ReportsUnsupportedFormat(CancellationToken cancellationToken)
    {
        var source = "P7\nWIDTH 1\nHEIGHT 1\nMAXVAL 255\nDEPTH 1\nTUPLTYPE rainfall\nENDHDR\nA"u8.ToArray();
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(size).IsEqualTo(new(1, 1));
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<NotSupportedException>();
    }
}
