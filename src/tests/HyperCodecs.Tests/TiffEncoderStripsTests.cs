// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the TIFF encoder's compression choice and its handling of images with many strips.</summary>
public sealed class TiffEncoderStripsTests
{
    /// <summary>The height of a one-pixel-wide image that needs more strips than fit on the stack, for every compression.</summary>
    private const int ManyStripsHeight = 540_000;

    /// <summary>A compression value that the encoder does not define.</summary>
    private const int UndefinedCompression = 12_345;

    /// <summary>The compression values that the encoder defines.</summary>
    private static readonly int[] Defined =
    [
        (int)TiffEncodingCompression.Uncompressed,
        (int)TiffEncodingCompression.Lzw,
        (int)TiffEncodingCompression.Deflate,
        (int)TiffEncodingCompression.PackBits,
        (int)TiffEncodingCompression.Zstandard,
    ];

    /// <summary>Values that are not defined, including each defined value's neighbours and the default's.</summary>
    private static readonly int[] Undefined =
    [
        .. Defined.SelectMany(static value => new[] { value - 1, value + 1 }).Except(Defined).Except([(int)TiffEncodingCompression.Default]),
        -1,
        UndefinedCompression,
    ];

    /// <summary>Checks that the default compression is stored uncompressed and that an undefined one is refused.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_DefaultAndUndefinedCompression_UsesUncompressedOrThrows(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        byte[] pixels = [1, 2, 3, byte.MaxValue];
        var writer = new ArrayBufferWriter<byte>();
        TiffImages.Encode(pixels, size, writer, TiffEncodingCompression.Default, cancellationToken);
        var decoded = new byte[pixels.Length];
        await Assert.That(TiffImages.Decode(writer.WrittenMemory, 0, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded).IsEquivalentTo(pixels);
        foreach (var undefined in Undefined)
        {
            await Assert.That(() => TiffImages.Encode(pixels, size, new ArrayBufferWriter<byte>(), (TiffEncodingCompression)undefined, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Checks that an image with many strips round-trips through every strip compression.</summary>
    /// <param name="compression">The compression to use.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((int)TiffEncodingCompression.Lzw)]
    [Arguments((int)TiffEncodingCompression.PackBits)]
    [Arguments((int)TiffEncodingCompression.Deflate)]
    [Arguments((int)TiffEncodingCompression.Zstandard)]
    public async Task Encode_ManyStrips_RoundTrips(int compression, CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, ManyStripsHeight);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var offset = ImageSize.PixelBytes - 1; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            pixels[offset] = byte.MaxValue;
        }

        var writer = new ArrayBufferWriter<byte>();
        TiffImages.Encode(pixels, size, writer, (TiffEncodingCompression)compression, cancellationToken);
        var decoded = new byte[pixels.Length];
        await Assert.That(TiffImages.Decode(writer.WrittenMemory, 0, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }
}
