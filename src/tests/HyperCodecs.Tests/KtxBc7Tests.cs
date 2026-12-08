// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks BC7 texture storage and routing in both KTX containers.</summary>
public sealed class KtxBc7Tests
{
    /// <summary>The offset of the OpenGL internal format field in a KTX 1 header.</summary>
    private const int OpenGlStorageOffset = 28;

    /// <summary>The offset of the Vulkan format field in a KTX 2 header.</summary>
    private const int VulkanStorageOffset = 12;

    /// <summary>The first level index byte in a KTX 2 file.</summary>
    private const int LevelOffset = 80;

    /// <summary>Gets the Khronos data format descriptor for KTX 2 BC7 sRGB, as little-endian bytes.</summary>
    private static ReadOnlySpan<byte> ExpectedDescriptor =>
    [
        0x2C, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x02, 0x00, 0x28, 0x00, 0x86, 0x01, 0x02, 0x00,
        0x03, 0x03, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x7F, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0xFF, 0xFF, 0xFF,
    ];

    /// <summary>Checks the descriptor, alignment, logical dimensions and colour of a partial BC7 image.</summary>
    /// <param name="version2">Whether to use the KTX 2 container.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodeBc7_OddDimensionsUseWholeBlocks(bool version2, CancellationToken cancellationToken)
    {
        ImageSize expectedSize = new(0x5, 0x3);
        ReadOnlySpan<byte> color = [0x21, 0x43, 0x65, 0x87];
        var redGreenBlueAlpha = new byte[expectedSize.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < redGreenBlueAlpha.Length; offset += ImageSize.PixelBytes)
        {
            color.CopyTo(redGreenBlueAlpha.AsSpan(offset));
        }

        var writer = new ArrayBufferWriter<byte>();
        if (version2)
        {
            KtxImages.EncodeVersion2(redGreenBlueAlpha, expectedSize, KtxTextureEncoding.Bc7, writer, cancellationToken);
            await AssertVersion2Header(writer.WrittenMemory);
        }
        else
        {
            KtxImages.EncodeVersion1(redGreenBlueAlpha, expectedSize, KtxTextureEncoding.Bc7, writer, cancellationToken);
            const uint OpenGlBc7Srgb = 0x8E8D;
            await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(writer.WrittenSpan[OpenGlStorageOffset..])).IsEqualTo(OpenGlBc7Srgb);
        }

        var decoded = new byte[redGreenBlueAlpha.Length];
        var size = KtxImages.Decode(writer.WrittenSpan, decoded, cancellationToken);
        await Assert.That(size).IsEqualTo(expectedSize);
        await Assert.That(decoded.AsSpan().SequenceEqual(redGreenBlueAlpha)).IsTrue();
    }

    /// <summary>Checks that reversed vertical orientation still reverses logical rows across BC7 block boundaries.</summary>
    /// <param name="cancellationToken">Cancels texture processing.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DecodeBc7_BottomUpOrientationReversesRows(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 5;
        const int RowBytes = Width * ImageSize.PixelBytes;
        var size = new ImageSize(Width, Height);
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount];
        redGreenBlueAlpha.AsSpan().Fill(byte.MaxValue);
        redGreenBlueAlpha.AsSpan(0, RowBytes * (Height - 1)).Clear();
        var writer = new ArrayBufferWriter<byte>();
        KtxImages.EncodeVersion1(redGreenBlueAlpha, size, KtxTextureEncoding.Bc7, writer, cancellationToken);
        var file = writer.WrittenSpan.ToArray();
        var orientation = file.AsSpan().IndexOf("T=d"u8);
        file[orientation + "T="u8.Length] = (byte)'u';
        var decoded = new byte[redGreenBlueAlpha.Length];
        _ = KtxImages.Decode(file, decoded, cancellationToken);
        await Assert.That(decoded.AsSpan(0, RowBytes).ContainsAnyExcept(byte.MaxValue)).IsFalse();
        await Assert.That(decoded.AsSpan(RowBytes).ContainsAnyExcept((byte)0)).IsFalse();
    }

    /// <summary>Checks the independently specified KTX 2 BC7 header and payload extents.</summary>
    /// <param name="file">The generated KTX 2 bytes.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertVersion2Header(ReadOnlyMemory<byte> file)
    {
        const uint VulkanBc7Srgb = 146;
        const int DescriptorOffset = 104;
        const ulong PayloadOffset = 176;
        const ulong PayloadLength = 32;
        var bytes = file.Span;
        var format = BinaryPrimitives.ReadUInt32LittleEndian(bytes[VulkanStorageOffset..]);
        var position = BinaryPrimitives.ReadUInt64LittleEndian(bytes[LevelOffset..]);
        var length = BinaryPrimitives.ReadUInt64LittleEndian(bytes[(LevelOffset + sizeof(ulong))..]);
        var matchingDescriptor = bytes.Slice(DescriptorOffset, ExpectedDescriptor.Length).SequenceEqual(ExpectedDescriptor);
        await Assert.That(format).IsEqualTo(VulkanBc7Srgb);
        await Assert.That(position).IsEqualTo(PayloadOffset);
        await Assert.That(length).IsEqualTo(PayloadLength);
        await Assert.That(matchingDescriptor).IsTrue();
    }
}
