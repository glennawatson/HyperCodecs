// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Decodes hand-built KTX 1 files that use each supported OpenGL texel and block format.</summary>
public sealed class KtxOpenGlDecodeTests
{
    /// <summary>The size of the fixed KTX 1 header.</summary>
    private const int HeaderLength = 64;

    /// <summary>The width of the uncompressed test images.</summary>
    private const int TexelWidth = 8;

    /// <summary>The width and height of the block-compressed test images.</summary>
    private const int BlockSize = 6;

    /// <summary>The padded length of the orientation entry.</summary>
    private const int PaddedOrientation = 24;

    /// <summary>The bytes in one BC1 block.</summary>
    private const int Bc1BlockBytes = 8;

    /// <summary>The number of blocks in a clipped test image.</summary>
    private const int BlocksPerImage = 4;

    /// <summary>The number of fields written after the identifier.</summary>
    private const int FieldCount = 13;

    /// <summary>The KTX 1 identifier.</summary>
    private static readonly byte[] Identifier = [0xAB, 0x4B, 0x54, 0x58, 0x20, 0x31, 0x31, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Decodes an uncompressed texture of every layout, in both byte orders.</summary>
    /// <param name="type">The OpenGL transfer type.</param>
    /// <param name="components">The OpenGL component format.</param>
    /// <param name="texelBytes">The stored bytes per texel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x1401U, 0x1903U, 1)]
    [Arguments(0x1401U, 0x8227U, 2)]
    [Arguments(0x1401U, 0x1907U, 3)]
    [Arguments(0x1401U, 0x80E0U, 3)]
    [Arguments(0x1401U, 0x1908U, 4)]
    [Arguments(0x1401U, 0x80E1U, 4)]
    [Arguments(0x1401U, 0x1906U, 1)]
    [Arguments(0x1401U, 0x1909U, 1)]
    [Arguments(0x1401U, 0x190AU, 2)]
    [Arguments(0x1403U, 0x1903U, 2)]
    [Arguments(0x1403U, 0x8227U, 4)]
    [Arguments(0x1403U, 0x1907U, 6)]
    [Arguments(0x1403U, 0x80E0U, 6)]
    [Arguments(0x1403U, 0x1908U, 8)]
    [Arguments(0x1403U, 0x80E1U, 8)]
    [Arguments(0x1403U, 0x1906U, 2)]
    [Arguments(0x1403U, 0x1909U, 2)]
    [Arguments(0x1403U, 0x190AU, 4)]
    [Arguments(0x8363U, 0x1907U, 2)]
    [Arguments(0x8364U, 0x1907U, 2)]
    [Arguments(0x8033U, 0x1908U, 2)]
    [Arguments(0x8365U, 0x1908U, 2)]
    [Arguments(0x8034U, 0x1908U, 2)]
    [Arguments(0x8366U, 0x1908U, 2)]
    [Arguments(0x8033U, 0x80E1U, 2)]
    public async Task Decode_UncompressedLayout_FillsEveryPixel(uint type, uint components, int texelBytes, CancellationToken cancellationToken)
    {
        var typeSize = type is 0x1401U ? 1 : sizeof(ushort);
        var payload = new byte[TexelWidth * texelBytes];
        new SeededRandom(unchecked((int)(type ^ components))).NextBytes(payload);
        foreach (var bigEndian in new[] { false, true })
        {
            var file = Build(new(type, components, 0x8058U, typeSize, TexelWidth, 1), payload, bigEndian);
            var pixels = new byte[TexelWidth * sizeof(uint)];
            var size = KtxImages.Decode(file, pixels, cancellationToken);
            await Assert.That(size).IsEqualTo(new(TexelWidth, 1));
        }
    }

    /// <summary>Decodes an alpha-only and a luminance texture to their expected pixels.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AlphaAndLuminance_ExpandToRgba(CancellationToken cancellationToken)
    {
        byte[] payload = [0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x80];
        var alpha = Build(new(0x1401U, 0x1906U, 0x8058U, 1, TexelWidth, 1), payload, false);
        var luminance = Build(new(0x1401U, 0x1909U, 0x8058U, 1, TexelWidth, 1), payload, false);
        var alphaPixels = new byte[TexelWidth * sizeof(uint)];
        var luminancePixels = new byte[TexelWidth * sizeof(uint)];
        _ = KtxImages.Decode(alpha, alphaPixels, cancellationToken);
        _ = KtxImages.Decode(luminance, luminancePixels, cancellationToken);
        await Assert.That(alphaPixels[0]).IsEqualTo((byte)0);
        await Assert.That(alphaPixels[sizeof(uint) - 1]).IsEqualTo((byte)0x10);
        await Assert.That(luminancePixels[^sizeof(uint)]).IsEqualTo((byte)0x80);
        await Assert.That(luminancePixels[^1]).IsEqualTo((byte)0xFF);
    }

    /// <summary>Decodes every block-compressed format, which also reverses rows because KTX 1 defaults to a lower-left origin.</summary>
    /// <param name="internalFormat">The OpenGL compressed internal format.</param>
    /// <param name="blockBytes">The bytes in one block.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x83F0U, 8)]
    [Arguments(0x83F1U, 8)]
    [Arguments(0x83F2U, 16)]
    [Arguments(0x83F3U, 16)]
    [Arguments(0x8DBBU, 8)]
    [Arguments(0x8DBCU, 8)]
    [Arguments(0x8DBDU, 16)]
    [Arguments(0x8DBEU, 16)]
    [Arguments(0x8E8CU, 16)]
    public async Task Decode_BlockFormat_FillsClippedEdges(uint internalFormat, int blockBytes, CancellationToken cancellationToken)
    {
        var payload = new byte[BlocksPerImage * blockBytes];
        new SeededRandom((int)internalFormat).NextBytes(payload);
        var file = Build(new(0, 0, internalFormat, 1, BlockSize, BlockSize), payload, false);
        var pixels = new byte[BlockSize * BlockSize * sizeof(uint)];
        var size = KtxImages.Decode(file, pixels, cancellationToken);
        await Assert.That(size).IsEqualTo(new(BlockSize, BlockSize));
    }

    /// <summary>Decodes a block-compressed texture whose orientation reverses only the horizontal axis.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlockFormatWithHorizontalFlip_KeepsRowOrder(CancellationToken cancellationToken)
    {
        byte[] entry = [.. "KTXorientation\0S=l,T=d\0"u8];
        var metadata = new byte[sizeof(uint) + PaddedOrientation];
        BinaryPrimitives.WriteUInt32LittleEndian(metadata, (uint)entry.Length);
        entry.CopyTo(metadata, sizeof(uint));
        var payload = new byte[BlocksPerImage * Bc1BlockBytes];
        new SeededRandom(0x31).NextBytes(payload);
        var file = Build(new(0, 0, 0x83F0U, 1, BlockSize, BlockSize), payload, false, metadata);
        var pixels = new byte[BlockSize * BlockSize * sizeof(uint)];
        var size = KtxImages.Decode(file, pixels, cancellationToken);
        await Assert.That(size).IsEqualTo(new(BlockSize, BlockSize));
    }

    /// <summary>Builds a one-level KTX 1 file without metadata.</summary>
    /// <param name="texture">The header fields.</param>
    /// <param name="payload">The level data.</param>
    /// <param name="bigEndian">Whether the header and sizes are big-endian.</param>
    /// <param name="metadata">The optional key/value section.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] Build(Texture texture, byte[] payload, bool bigEndian, byte[]? metadata = null)
    {
        var (type, components, internalFormat, typeSize, width, height) = texture;
        metadata ??= [];
        var dataStart = HeaderLength + metadata.Length;
        var file = new byte[dataStart + sizeof(uint) + payload.Length];
        Identifier.CopyTo(file, 0);
        uint[] fields =
        [
            0x04030201,
            type,
            (uint)typeSize,
            components,
            internalFormat,
            components,
            (uint)width,
            (uint)height,
            0,
            0,
            1,
            1,
            (uint)metadata.Length,
        ];
        for (var index = 0; index < FieldCount; index++)
        {
            var value = fields[index];
            var target = file.AsSpan(Identifier.Length + (index * sizeof(uint)));
            if (bigEndian && index > 0)
            {
                BinaryPrimitives.WriteUInt32BigEndian(target, value);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(target, value);
            }
        }

        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(Identifier.Length), 0x01020304);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(dataStart), (uint)payload.Length);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(dataStart), (uint)payload.Length);
        }

        metadata.CopyTo(file, HeaderLength);
        payload.CopyTo(file, dataStart + sizeof(uint));
        return file;
    }

    /// <summary>The header fields that vary between test files.</summary>
    /// <param name="Type">The glType.</param>
    /// <param name="Components">The glFormat.</param>
    /// <param name="InternalFormat">The glInternalFormat.</param>
    /// <param name="TypeSize">The glTypeSize.</param>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    private readonly record struct Texture(uint Type, uint Components, uint InternalFormat, int TypeSize, int Width, int Height);
}
