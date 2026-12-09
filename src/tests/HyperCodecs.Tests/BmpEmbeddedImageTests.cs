// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks BMP files that wrap a PNG or JPEG stream.</summary>
public sealed class BmpEmbeddedImageTests
{
    /// <summary>The bytes of a bitmap information header.</summary>
    private const int HeaderLength = 40;

    /// <summary>The compression code for an embedded JPEG stream.</summary>
    private const uint JpegCompression = 4;

    /// <summary>The compression code for an embedded PNG stream.</summary>
    private const uint PngCompression = 5;

    /// <summary>The width of the embedded PNG.</summary>
    private const int PngWidth = 0x02;

    /// <summary>The name of the JPEG fixture.</summary>
    private const string JpegFixture = "image-baseline.jpg";

    /// <summary>Rejects embedded data that does not start with the expected signature.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(JpegCompression)]
    [Arguments(PngCompression)]
    public async Task DecodeDib_WrongSignature_Throws(uint compression, CancellationToken cancellationToken)
    {
        var dib = CreateDib(1, 1, compression, [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08]);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => BmpImages.DecodeDib(dib, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an embedded image whose size differs from the header.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(JpegCompression)]
    [Arguments(PngCompression)]
    public async Task DecodeDib_MismatchedSize_Throws(uint compression, CancellationToken cancellationToken)
    {
        var stream = await CreateStreamAsync(compression, cancellationToken);
        var size = ImageDecoders.GetSize(stream, cancellationToken);
        var dib = CreateDib(size.Width + 1, size.Height, compression, stream);
        var output = new byte[(size.Width + 1) * size.Height * ImageSize.PixelBytes];
        await Assert.That(() => BmpImages.DecodeDib(dib, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes an embedded image whose size matches the header.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(JpegCompression)]
    [Arguments(PngCompression)]
    public async Task DecodeDib_MatchingSize_Decodes(uint compression, CancellationToken cancellationToken)
    {
        var stream = await CreateStreamAsync(compression, cancellationToken);
        var size = ImageDecoders.GetSize(stream, cancellationToken);
        var dib = CreateDib(size.Width, size.Height, compression, stream);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(BmpImages.DecodeDib(dib, output, cancellationToken)).IsEqualTo(size);
    }

    /// <summary>Builds the stream to embed.</summary>
    /// <param name="compression">The compression code that selects the stream type.</param>
    /// <param name="cancellationToken">Cancels reading or encoding.</param>
    /// <returns>The PNG or JPEG bytes.</returns>
    private static async Task<byte[]> CreateStreamAsync(uint compression, CancellationToken cancellationToken)
    {
        if (compression == JpegCompression)
        {
            return await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", JpegFixture), cancellationToken);
        }

        var writer = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.Png, new byte[ImageSize.PixelBytes * PngWidth], new(PngWidth, 1), writer, cancellationToken);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Builds a DIB that wraps a compressed stream.</summary>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <param name="compression">The compression code.</param>
    /// <param name="stream">The embedded stream.</param>
    /// <returns>The DIB.</returns>
    private static byte[] CreateDib(int width, int height, uint compression, byte[] stream)
    {
        var dib = new byte[HeaderLength + stream.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, HeaderLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x04), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x08), height);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(0x0C), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(0x10), compression);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(0x14), stream.Length);
        stream.CopyTo(dib, HeaderLength);
        return dib;
    }
}
