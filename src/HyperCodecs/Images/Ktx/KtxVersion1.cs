// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Ktx;

/// <summary>Reads and writes the KTX 1 file structure.</summary>
internal static class KtxVersion1
{
    /// <summary>The header size in bytes.</summary>
    private const int HeaderLength = 64;

    /// <summary>The byte offset of the endian field.</summary>
    private const int EndianOffset = 12;

    /// <summary>The byte offset of the type field.</summary>
    private const int TypeOffset = 16;

    /// <summary>The byte offset of the type size field.</summary>
    private const int TypeSizeOffset = 20;

    /// <summary>The byte offset of the format field.</summary>
    private const int FormatOffset = 24;

    /// <summary>The byte offset of the internal format field.</summary>
    private const int InternalFormatOffset = 28;

    /// <summary>The byte offset of the base format field.</summary>
    private const int BaseFormatOffset = 32;

    /// <summary>The byte offset of the width field.</summary>
    private const int WidthOffset = 36;

    /// <summary>The byte offset of the height field.</summary>
    private const int HeightOffset = 40;

    /// <summary>The byte offset of the depth field.</summary>
    private const int DepthOffset = 44;

    /// <summary>The byte offset of the layers field.</summary>
    private const int LayersOffset = 48;

    /// <summary>The byte offset of the faces field.</summary>
    private const int FacesOffset = 52;

    /// <summary>The byte offset of the levels field.</summary>
    private const int LevelsOffset = 56;

    /// <summary>The byte offset of the metadata field.</summary>
    private const int MetadataOffset = 60;

    /// <summary>The metadata size in bytes.</summary>
    private const int MetadataLength = 28;

    /// <summary>The byte offset of the image size field.</summary>
    private const int ImageSizeOffset = HeaderLength + MetadataLength;

    /// <summary>The prefix size in bytes.</summary>
    private const int PrefixLength = ImageSizeOffset + sizeof(uint);

    /// <summary>The KTX byte-order marker for little endian data.</summary>
    private const uint LittleEndian = 0x04030201;

    /// <summary>The KTX byte-order marker for big endian data.</summary>
    private const uint BigEndian = 0x01020304;

    /// <summary>Gets the KTX 1 identifier.</summary>
    internal static ReadOnlySpan<byte> Signature => [0xAB, 0x4B, 0x54, 0x58, 0x20, 0x31, 0x31, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Validates the file structure and locates a KTX 1 image.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="image">The selected image coordinates.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The selected image layout.</returns>
    /// <exception cref="InvalidDataException">The KTX 1 header or data is invalid.</exception>
    internal static KtxLayout Read(ReadOnlySpan<byte> source, KtxSubimage image, CancellationToken token)
    {
        var header = KtxBounds.Slice(source, 0, HeaderLength);
        var bigEndian = BinaryPrimitives.ReadUInt32LittleEndian(header[EndianOffset..]) switch
        {
            LittleEndian => false,
            BigEndian => true,
            _ => throw new InvalidDataException("Invalid KTX 1 byte-order marker."),
        };
        var format = ReadFormat(header, bigEndian);
        var shape = ReadShape(header, bigEndian);
        var metadataLength = KtxBounds.Index(KtxMetadata.ReadWord(header[MetadataOffset..], bigEndian));
        var metadata = KtxBounds.Slice(source, HeaderLength, metadataLength);
        var transform = KtxMetadata.Read(metadata, shape, true, bigEndian, KtxAlphaMode.Straight, token);
        var index = shape.Select(image, transform.FlipZ);
        var sizesOffset = KtxBounds.Add(HeaderLength, metadataLength);
        var payload = ReadLevels(source, sizesOffset, shape, format, new(image.Level, index), bigEndian, token);
        var size = shape.SizeAt(image.Level);
        return new(shape.Information(1), size, format, transform, format.RowStride(size.Width, true), payload, bigEndian);
    }

    /// <summary>Writes one top-left straight RGBA8 or BC7 image using KTX 1.</summary>
    /// <param name="pixels">The packed image bytes.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="bc7">Whether the stored texels are BC7 blocks.</param>
    /// <param name="output">The file output.</param>
    /// <param name="token">Cancels writing.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, ImageSize size, bool bc7, IBufferWriter<byte> output, CancellationToken token)
    {
        var prefix = output.GetSpan(PrefixLength)[..PrefixLength];
        prefix.Clear();
        Signature.CopyTo(prefix);
        WriteHeader(prefix, size, bc7);
        KtxMetadata.WriteEntry(prefix[HeaderLength..], "KTXorientation\0S=r,T=d\0"u8);
        BinaryPrimitives.WriteUInt32LittleEndian(prefix[ImageSizeOffset..], KtxImagePayload.GetLength(size, bc7));
        output.Advance(PrefixLength);
        KtxImagePayload.Write(pixels, size, bc7, output, token);
    }

    /// <summary>Validates glType, glFormat, and their storage size.</summary>
    /// <param name="header">The complete file header.</param>
    /// <param name="bigEndian">Whether header fields are big-endian.</param>
    /// <returns>The texel format.</returns>
    /// <exception cref="InvalidDataException">The stored type size does not match the texel format.</exception>
    private static KtxPixelFormat ReadFormat(ReadOnlySpan<byte> header, bool bigEndian)
    {
        var format = KtxOpenGlFormats.Resolve(
            KtxMetadata.ReadWord(header[TypeOffset..], bigEndian),
            KtxMetadata.ReadWord(header[FormatOffset..], bigEndian),
            KtxMetadata.ReadWord(header[InternalFormatOffset..], bigEndian));
        if (KtxMetadata.ReadWord(header[TypeSizeOffset..], bigEndian) != (uint)format.TypeBytes)
        {
            throw new InvalidDataException("KTX 1 glType and glTypeSize disagree.");
        }

        return format;
    }

    /// <summary>Reads the texture dimensions and mipmap, array and face counts.</summary>
    /// <param name="header">The complete file header.</param>
    /// <param name="bigEndian">Whether fields are big-endian.</param>
    /// <returns>The texture shape.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static KtxShape ReadShape(ReadOnlySpan<byte> header, bool bigEndian) => KtxShape.Read(
        KtxMetadata.ReadWord(header[WidthOffset..], bigEndian),
        KtxMetadata.ReadWord(header[HeightOffset..], bigEndian),
        KtxMetadata.ReadWord(header[DepthOffset..], bigEndian),
        KtxMetadata.ReadWord(header[LayersOffset..], bigEndian),
        KtxMetadata.ReadWord(header[FacesOffset..], bigEndian),
        KtxMetadata.ReadWord(header[LevelsOffset..], bigEndian));

    /// <summary>Checks KTX 1 imageSize fields and selects one image.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="offset">The offset of the first size field.</param>
    /// <param name="shape">The texture shape.</param>
    /// <param name="format">The texel format.</param>
    /// <param name="selection">The requested mipmap level and subimage.</param>
    /// <param name="bigEndian">Whether size fields are big-endian.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>The selected image location.</returns>
    /// <exception cref="InvalidDataException">The mipmap level sizes do not match the texture layout.</exception>
    private static KtxPayload ReadLevels(
        ReadOnlySpan<byte> source,
        int offset,
        KtxShape shape,
        KtxPixelFormat format,
        KtxLevelSelection selection,
        bool bigEndian,
        CancellationToken token)
    {
        var perFace = shape.Faces == KtxShape.CubeFaces && shape.Layers == 0;
        var selected = default(KtxPayload);
        for (var level = 0; level < shape.Levels; level++)
        {
            token.ThrowIfCancellationRequested();
            var declaredSize = KtxMetadata.ReadWord(KtxBounds.Slice(source, offset, sizeof(uint)), bigEndian);
            offset = KtxBounds.Add(offset, sizeof(uint));
            var size = shape.SizeAt(level);
            var imageLength = KtxBounds.Multiply(format.RowStride(size.Width, true), format.Units(size.Height));
            var levelLength = KtxBounds.Multiply(imageLength, shape.ImagesAt(level));

            // Supported rows and blocks already meet the four-byte cube and mipmap alignment.
            if (declaredSize != (uint)(perFace ? imageLength : levelLength))
            {
                throw new InvalidDataException("KTX 1 imageSize does not match its mip level.");
            }

            if (level == selection.Level)
            {
                selected = KtxPayload.Direct(offset, KtxBounds.Multiply(imageLength, selection.Image), imageLength);
            }

            offset = KtxBounds.Add(offset, levelLength);
        }

        if (offset != source.Length)
        {
            throw new InvalidDataException("KTX 1 mip levels do not match file length.");
        }

        return selected;
    }

    /// <summary>Writes the OpenGL storage identifier and dimensions of one KTX 1 image.</summary>
    /// <param name="header">The zero-initialized output header.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="bc7">Whether the stored texels are BC7 blocks.</param>
    private static void WriteHeader(Span<byte> header, ImageSize size, bool bc7)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(header[EndianOffset..], LittleEndian);
        BinaryPrimitives.WriteUInt32LittleEndian(header[TypeOffset..], bc7 ? 0 : KtxOpenGlFormats.UnsignedByte);
        BinaryPrimitives.WriteUInt32LittleEndian(header[TypeSizeOffset..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header[FormatOffset..], bc7 ? 0 : KtxOpenGlFormats.RedGreenBlueAlpha);
        BinaryPrimitives.WriteUInt32LittleEndian(header[InternalFormatOffset..], bc7 ? KtxOpenGlFormats.Bc7Srgb : KtxOpenGlFormats.Srgb8Alpha8);
        BinaryPrimitives.WriteUInt32LittleEndian(header[BaseFormatOffset..], KtxOpenGlFormats.RedGreenBlueAlpha);
        BinaryPrimitives.WriteUInt32LittleEndian(header[WidthOffset..], (uint)size.Width);
        BinaryPrimitives.WriteUInt32LittleEndian(header[HeightOffset..], (uint)size.Height);
        BinaryPrimitives.WriteUInt32LittleEndian(header[FacesOffset..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header[LevelsOffset..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header[MetadataOffset..], MetadataLength);
    }
}
