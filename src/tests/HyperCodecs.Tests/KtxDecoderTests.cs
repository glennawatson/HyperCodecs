// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks KTX mip indices, byte order, texture shapes, transforms and level compression.</summary>
public sealed class KtxDecoderTests
{
    /// <summary>The specified ktx2 pixels for this layout.</summary>
    private const int Ktx2Pixels = 220;

    /// <summary>The specified ktx2 scheme for this layout.</summary>
    private const int Ktx2Scheme = 44;

    /// <summary>The ktx2 encoded size in bytes.</summary>
    private const int Ktx2EncodedLength = 88;

    /// <summary>The specified ktx2 orientation for this layout.</summary>
    private const int Ktx2Orientation = 215;

    /// <summary>The byte offset of the layer count field.</summary>
    private const int LayerCountOffset = 32;

    /// <summary>Checks unsigned 16-bit components, row unpack alignment, and the default OpenGL row origin.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DecodeVersion1_BigEndianPaddedRedGreenBlue16(CancellationToken cancellationToken)
    {
        const int Height = 2;
        var bytes = Convert.FromHexString(
            "AB4B5458203131BB0D0A1A0A04030201"
            + "0000140300000002000019070000805400001907"
            + "00000001000000020000000000000000000000010000000100000000"
            + "00000010102030405000A5A5FFFF80000000A5A5");
        var decoded = new byte[Height * ImageSize.PixelBytes];
        var size = KtxImages.Decode(bytes, decoded, cancellationToken);
        await Assert.That(size).IsEqualTo(new(1, Height));
        await Assert.That(Convert.ToHexString(decoded)).IsEqualTo("FF8000FF103050FF");
    }

    /// <summary>Checks BC1 expansion when the logical dimensions do not occupy a full block.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DecodeVersion1_Bc1ClipsToLogicalDimensions(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 2;
        var bytes = Convert.FromHexString(
            "AB4B5458203131BB0D0A1A0A01020304"
            + "000000000100000000000000F083000007190000"
            + "03000000020000000000000000000000010000000100000000000000"
            + "0800000000F8000000000000");
        var image = new ImageSize(Width, Height);
        var decoded = new byte[image.RedGreenBlueAlphaByteCount];
        var size = KtxImages.Decode(bytes, decoded, cancellationToken);
        await Assert.That(size).IsEqualTo(image);
        await Assert.That(Convert.ToHexString(decoded)).IsEqualTo("FF0000FFFF0000FFFF0000FFFF0000FFFF0000FFFF0000FF");
    }

    /// <summary>Checks the single-face imageSize rule for non-array cubemaps.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DecodeVersion1_CubemapSelectsIndexedFace(CancellationToken cancellationToken)
    {
        const int Face = 4;
        const int CubeFaces = 6;
        var bytes = Convert.FromHexString(
            "AB4B5458203131BB0D0A1A0A01020304"
            + "0114000001000000081900005880000008190000"
            + "01000000010000000000000000000000060000000100000000000000"
            + "04000000110000FF220000FF330000FF440000FF550000FF660000FF");
        var decoded = new byte[ImageSize.PixelBytes];
        _ = KtxImages.Decode(bytes, decoded, new(0, 0, Face, 0), cancellationToken);
        await Assert.That(KtxImages.GetInformation(bytes, cancellationToken).FaceCount).IsEqualTo(CubeFaces);
        await Assert.That(Convert.ToHexString(decoded)).IsEqualTo("550000FF");
    }

    /// <summary>Checks smallest-first on-disk order, the base-first index and 12-byte RGB mip alignment.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DecodeVersion2_RedGreenBlueMipmapsUseIndependentOffsetsAndPadding(CancellationToken cancellationToken)
    {
        const int BaseWidth = 2;
        var bytes = Convert.FromHexString(
            "AB4B5458203230BB0D0A1A0A"
            + "170000000100000002000000010000000000000000000000010000000200000000000000"
            + "800000004C000000000000000000000000000000000000000000000000000000"
            + "D80000000000000006000000000000000600000000000000"
            + "CC0000000000000003000000000000000300000000000000"
            + "4C000000000000000200480001010100000000000300000000000000"
            + "000007000000000000000000FF000000"
            + "080007010000000000000000FF000000"
            + "100007020000000000000000FF000000"
            + "AABBCC000000000000000000112233445566");
        var pixels = new byte[BaseWidth * ImageSize.PixelBytes];
        var level = new KtxSubimage(1, 0, 0, 0);
        await Assert.That(KtxImages.GetSize(bytes, level, cancellationToken)).IsEqualTo(new(1, 1));
        var size = KtxImages.Decode(bytes, pixels, cancellationToken);
        await Assert.That(size).IsEqualTo(new(BaseWidth, 1));
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("112233FF445566FF");
        _ = KtxImages.Decode(bytes, pixels, level, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels.AsSpan(0, ImageSize.PixelBytes))).IsEqualTo("AABBCCFF");
        bytes[0xCF] = 1;
        await Assert.That(() => KtxImages.GetSize(bytes, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks horizontal and vertical orientation with a row wide enough for SIMD reversal and a scalar tail.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DecodeVersion2_OrientationReflectsBothAxes(CancellationToken cancellationToken)
    {
        const int Width = 9;
        const int Height = 2;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        const int rowPixels = Width * Height;
        for (var pixel = 0; pixel < rowPixels; pixel++)
        {
            pixels[pixel * ImageSize.PixelBytes] = (byte)pixel;
        }

        var writer = new ArrayBufferWriter<byte>();
        KtxImages.EncodeVersion2(pixels, size, writer, cancellationToken);
        var file = writer.WrittenSpan.ToArray();
        file[Ktx2Orientation] = (byte)'l';
        file[Ktx2Orientation + 1] = (byte)'u';
        var decoded = new byte[pixels.Length];
        _ = KtxImages.Decode(file, decoded, cancellationToken);
        await Assert.That(Convert.ToHexString(decoded)).IsEqualTo(
            "11000000100000000F0000000E0000000D0000000C0000000B0000000A00000009000000"
            + "080000000700000006000000050000000400000003000000020000000100000000000000");
    }

    /// <summary>Checks that swizzle acts on straight samples after correcting alpha in linear light.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DecodeVersion2_PremultipliedSrgbUsesLinearLightBeforeSwizzling(CancellationToken cancellationToken)
    {
        const int DescriptorFlags = 119;
        const int MetadataLengthOffset = 60;
        const int LevelOffset = 80;
        const int CombinedMetadataLength = 44;
        byte[] swizzle = [0x10, 0x00, 0x00, 0x00, .."KTXswizzle\0b0r1\0"u8];
        var writer = new ArrayBufferWriter<byte>();
        KtxImages.EncodeVersion2([0x80, 0x00, 0x00, 0x80], new(1, 1), writer, cancellationToken);
        var file = new byte[writer.WrittenCount + swizzle.Length];
        writer.WrittenSpan[..Ktx2Pixels].CopyTo(file);
        var pixelsOffset = Ktx2Pixels + swizzle.Length;
        swizzle.CopyTo(file.AsSpan(Ktx2Pixels));
        writer.WrittenSpan[Ktx2Pixels..].CopyTo(file.AsSpan(pixelsOffset));
        file[DescriptorFlags] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(MetadataLengthOffset), CombinedMetadataLength);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(LevelOffset), (ulong)pixelsOffset);
        var decoded = new byte[ImageSize.PixelBytes];
        _ = KtxImages.Decode(file, decoded, cancellationToken);
        await Assert.That(Convert.ToHexString(decoded)).IsEqualTo("0000AFFF");
    }

    /// <summary>Checks zlib's RFC 1950 framing using an independently formed uncompressed deflate block.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DecodeVersion2_ZlibStoredBlockInflatesIntoCallerBuffer(CancellationToken cancellationToken)
    {
        const uint Scheme = 3;
        byte[] payload = [0x78, 0x01, 0x01, 0x04, 0x00, 0xFB, 0xFF, 0x12, 0x23, 0x34, 0x45, 0x01, 0x62, 0x00, 0xAF];
        var bytes = Supercompressed(payload, Scheme, 1, cancellationToken);
        var pixels = new byte[ImageSize.PixelBytes];
        _ = KtxImages.Decode(bytes, pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("12233445");
        bytes[^1] ^= 1;
        await Assert.That(() => KtxImages.Decode(bytes, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks frame skipping, empty frame checksums, and selecting a layer after zstd decompression.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DecodeVersion2_ZstandardConcatenatedFramesAndLayerSelection(CancellationToken cancellationToken)
    {
        const int Layers = 2;
        const uint Scheme = 2;
        byte[] payload =
        [
            0x50, 0x2A, 0x4D, 0x18, 0x01, 0x00, 0x00, 0x00, 0xAA,
            0x28, 0xB5, 0x2F, 0xFD, 0x24, 0x00, 0x01, 0x00, 0x00, 0x99, 0xE9, 0xD8, 0x51,
            0x28, 0xB5, 0x2F, 0xFD, 0x20, 0x04, 0x23, 0x00, 0x00, 0xA5,
            0x28, 0xB5, 0x2F, 0xFD, 0x20, 0x04, 0x21, 0x00, 0x00, 0x40, 0x50, 0x60, 0xFF,
        ];
        var bytes = Supercompressed(payload, Scheme, Layers, cancellationToken);
        var pixels = new byte[ImageSize.PixelBytes];
        _ = KtxImages.Decode(bytes, pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("A5A5A5A5");
        _ = KtxImages.Decode(bytes, pixels, new(0, 1, 0, 0), cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("405060FF");
    }

    /// <summary>Decodes a mip whose Zstandard frame uses a literal copy and a repeated match.</summary>
    /// <param name="cancellationToken">Cancels texture encoding or decoding.</param>
    /// <returns>The decoded size and per-pixel assertions.</returns>
    [Test]
    public async Task DecodeVersion2_ZstandardEntropyFrame_RecoversEveryPixel(CancellationToken cancellationToken)
    {
        const int Width = 16;
        const int Height = 2;
        const uint Scheme = 2;
        var size = new ImageSize(Width, Height);
        var payload = Convert.FromHexString("28B52FFD24805D000020259943FF0100F9D41101228A7C96");
        var bytes = Supercompressed(payload, Scheme, 1, size, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(KtxImages.Decode(bytes, pixels, cancellationToken)).IsEqualTo(size);
        byte[] expectedPixel = [0x25, 0x99, 0x43, 0xFF];
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            await Assert.That(pixels.AsSpan(offset, ImageSize.PixelBytes).SequenceEqual(expectedPixel)).IsTrue();
        }
    }

    /// <summary>Replaces a one-image level's texels with a standards-derived supercompressed payload.</summary>
    /// <param name="payload">The encoded bytes.</param>
    /// <param name="scheme">The KTX supercompression identifier.</param>
    /// <param name="layers">The number of single-pixel layers represented by the payload.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The test KTX 2 file.</returns>
    private static byte[] Supercompressed(byte[] payload, uint scheme, int layers, CancellationToken token) =>
        Supercompressed(payload, scheme, layers, new(1, 1), token);

    /// <summary>Replaces an uncompressed level's texels with a supercompressed payload.</summary>
    /// <param name="payload">The encoded bytes.</param>
    /// <param name="scheme">The KTX supercompression identifier.</param>
    /// <param name="layers">The number of image layers represented by the payload.</param>
    /// <param name="size">The dimensions of one image layer.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The test KTX 2 file.</returns>
    private static byte[] Supercompressed(byte[] payload, uint scheme, int layers, ImageSize size, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        KtxImages.EncodeVersion2(new byte[size.RedGreenBlueAlphaByteCount], size, writer, token);
        var file = new byte[Ktx2Pixels + payload.Length];
        writer.WrittenSpan[..Ktx2Pixels].CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(Ktx2Scheme), scheme);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(Ktx2EncodedLength), (ulong)payload.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(Ktx2EncodedLength + sizeof(ulong)), (ulong)(layers * size.RedGreenBlueAlphaByteCount));
        if (layers != 1)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(LayerCountOffset), (uint)layers);
        }

        payload.CopyTo(file.AsSpan(Ktx2Pixels));
        return file;
    }
}
