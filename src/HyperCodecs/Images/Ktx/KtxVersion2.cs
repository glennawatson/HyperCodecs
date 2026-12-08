// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Compression.Zstandard;
using HyperCodecs.Images.Dds;

namespace HyperCodecs.Images.Ktx;

/// <summary>Reads and writes the KTX 2 file header and level index.</summary>
internal static class KtxVersion2
{
    /// <summary>The supported format version.</summary>
    private const int Version = 2;

    /// <summary>The header size in bytes.</summary>
    private const int HeaderLength = 80;

    /// <summary>The byte offset of the vk format field.</summary>
    private const int VulkanFormatOffset = 12;

    /// <summary>The byte offset of the type size field.</summary>
    private const int TypeSizeOffset = 16;

    /// <summary>The byte offset of the width field.</summary>
    private const int WidthOffset = 20;

    /// <summary>The byte offset of the height field.</summary>
    private const int HeightOffset = 24;

    /// <summary>The byte offset of the depth field.</summary>
    private const int DepthOffset = 28;

    /// <summary>The byte offset of the layers field.</summary>
    private const int LayersOffset = 32;

    /// <summary>The byte offset of the faces field.</summary>
    private const int FacesOffset = 36;

    /// <summary>The byte offset of the levels field.</summary>
    private const int LevelsOffset = 40;

    /// <summary>The byte offset of the scheme field.</summary>
    private const int SchemeOffset = 44;

    /// <summary>The byte offset of the descriptor field.</summary>
    private const int DescriptorOffset = 48;

    /// <summary>The byte offset of the descriptor length field.</summary>
    private const int DescriptorLengthOffset = 52;

    /// <summary>The byte offset of the metadata field.</summary>
    private const int MetadataOffset = 56;

    /// <summary>The byte offset of the metadata length field.</summary>
    private const int MetadataLengthOffset = 60;

    /// <summary>The byte offset of the global data field.</summary>
    private const int GlobalDataOffset = 64;

    /// <summary>The byte offset of the global data length field.</summary>
    private const int GlobalDataLengthOffset = 72;

    /// <summary>The level entry size in bytes.</summary>
    private const int LevelEntryLength = 24;

    /// <summary>The byte offset of the expanded length field.</summary>
    private const int ExpandedLengthOffset = 16;

    /// <summary>The byte offset of the output descriptor field.</summary>
    private const int OutputDescriptorOffset = HeaderLength + LevelEntryLength;

    /// <summary>The output metadata size in bytes.</summary>
    private const int OutputMetadataLength = 24;

    /// <summary>Gets the KTX 2 identifier.</summary>
    internal static ReadOnlySpan<byte> Signature => [0xAB, 0x4B, 0x54, 0x58, 0x20, 0x32, 0x30, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Validates the indices, metadata, and layout of a KTX 2 texture.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="image">The requested subimage.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The validated selected image layout.</returns>
    internal static KtxLayout Read(ReadOnlySpan<byte> source, KtxSubimage image, CancellationToken token)
    {
        var header = KtxBounds.Slice(source, 0, HeaderLength);
        var format = KtxVulkanFormats.Resolve(BinaryPrimitives.ReadUInt32LittleEndian(header[VulkanFormatOffset..]));
        var scheme = ReadScheme(header);
        var shape = ReadShape(header, format);
        var descriptorOffset = HeaderLength + (shape.Levels * LevelEntryLength);
        var descriptor = ReadDescriptor(source, header, descriptorOffset);
        var metadataOffset = KtxBounds.Add(descriptorOffset, descriptor.Length);
        var metadata = ReadMetadata(source, header, metadataOffset);
        var alphaMode = KtxDataFormat.Read(descriptor, format, scheme, token);
        var transform = KtxMetadata.Read(metadata, shape, false, false, alphaMode, token);
        var imageIndex = shape.Select(image, transform.FlipZ);
        var levelsOffset = KtxBounds.Add(metadataOffset, metadata.Length);
        var payload = ReadLevels(source, levelsOffset, shape, format, scheme, new(image.Level, imageIndex), token);
        var size = shape.SizeAt(image.Level);
        return new(shape.Information(Version), size, format, transform, format.RowStride(size.Width, false), payload, false);
    }

    /// <summary>Writes one KTX 2 sRGB image.</summary>
    /// <param name="pixels">The packed image bytes.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="bc7">Whether the stored texels are BC7 blocks.</param>
    /// <param name="output">The output writer.</param>
    /// <param name="token">Cancels writing.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, ImageSize size, bool bc7, IBufferWriter<byte> output, CancellationToken token)
    {
        var alignment = bc7 ? KtxImagePayload.BlockBytes : ImageSize.PixelBytes;
        var pixelsOffset = KtxBounds.Align(OutputDescriptorOffset + GetDescriptorLength(bc7) + OutputMetadataLength, alignment);
        var length = KtxImagePayload.GetLength(size, bc7);
        WritePrefix(output.GetSpan(pixelsOffset)[..pixelsOffset], size, bc7, KtxSupercompression.None, length, length);
        output.Advance(pixelsOffset);
        KtxImagePayload.Write(pixels, size, bc7, output, token);
    }

    /// <summary>Writes a single image level compressed as a dictionary-free Zstandard frame.</summary>
    /// <param name="pixels">The packed RGBA8 source.</param>
    /// <param name="size">The dimensions of the visible image.</param>
    /// <param name="bc7">Whether to encode BC7 blocks before supercompression.</param>
    /// <param name="output">The file writer.</param>
    /// <param name="token">Cancels encoding.</param>
    internal static void WriteZstandard(ReadOnlySpan<byte> pixels, ImageSize size, bool bc7, IBufferWriter<byte> output, CancellationToken token)
    {
        if (!bc7)
        {
            WriteZstandardPayload(pixels, size, false, output, token);
            return;
        }

        var length = KtxBounds.Index(KtxImagePayload.GetLength(size, true));
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var blocks = buffer.AsMemory(0, length);
            DdsBlockWriter.Write(pixels, size, DdsBlockFormat.Bc7, blocks, token);
            WriteZstandardPayload(blocks.Span, size, true, output, token);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Encodes in reserved output memory so the indexed length can be written before advancing it.</summary>
    /// <param name="payload">Uncompressed texel bytes or already packed BC7 blocks.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="bc7">Whether the inflated data is BC7.</param>
    /// <param name="output">The file writer.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void WriteZstandardPayload(ReadOnlySpan<byte> payload, ImageSize size, bool bc7, IBufferWriter<byte> output, CancellationToken token)
    {
        var pixelsOffset = OutputDescriptorOffset + GetDescriptorLength(bc7) + OutputMetadataLength;
        var capacity = ZstandardFrameEncoder.MaximumEncodedLength(payload.Length);
        var file = output.GetSpan(KtxBounds.Add(pixelsOffset, capacity));
        ZstandardEncoderWorkspace workspace = default;
        try
        {
            var length = ZstandardFrameEncoder.Encode(payload, file[pixelsOffset..], ref workspace, token);
            WritePrefix(file[..pixelsOffset], size, bc7, KtxSupercompression.Zstandard, (uint)length, (uint)payload.Length);
            output.Advance(pixelsOffset + length);
        }
        finally
        {
            workspace.Release();
        }
    }

    /// <summary>Writes the header, descriptor, metadata and level offsets for a single image.</summary>
    /// <param name="prefix">The file bytes before the first texel or compressed frame.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="bc7">Whether the texel layout uses BC7 blocks.</param>
    /// <param name="scheme">The method used for level supercompression.</param>
    /// <param name="storedLength">The level byte count as stored in the file.</param>
    /// <param name="expandedLength">The byte count after inflation.</param>
    private static void WritePrefix(Span<byte> prefix, ImageSize size, bool bc7, KtxSupercompression scheme, uint storedLength, uint expandedLength)
    {
        var format = bc7 ? KtxVulkanFormats.Bc7Srgb : KtxVulkanFormats.RedGreenBlueAlpha8Srgb;
        var descriptorLength = GetDescriptorLength(bc7);
        var metadataOffset = OutputDescriptorOffset + descriptorLength;
        prefix.Clear();
        Signature.CopyTo(prefix);
        WriteHeader(prefix, size, format, descriptorLength);
        BinaryPrimitives.WriteUInt32LittleEndian(prefix[SchemeOffset..], (uint)scheme);
        var entry = prefix[HeaderLength..];
        BinaryPrimitives.WriteUInt64LittleEndian(entry, (ulong)prefix.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(entry[sizeof(ulong)..], storedLength);
        BinaryPrimitives.WriteUInt64LittleEndian(entry[ExpandedLengthOffset..], expandedLength);
        var descriptor = prefix[OutputDescriptorOffset..metadataOffset];
        if (bc7)
        {
            KtxDataFormat.WriteBc7(descriptor);
        }
        else
        {
            KtxDataFormat.Write(descriptor);
        }

        KtxMetadata.WriteEntry(prefix[metadataOffset..], "KTXorientation\0rd\0"u8);
    }

    /// <summary>Gets the descriptor length for the selected texel layout.</summary>
    /// <param name="bc7">Whether the data is block-compressed.</param>
    /// <returns>The complete descriptor size.</returns>
    private static int GetDescriptorLength(bool bc7) => bc7 ? KtxDataFormat.Bc7DescriptorLength : KtxDataFormat.RedGreenBlueAlphaDescriptorLength;

    /// <summary>Reads the storage scheme and checks its global data requirements.</summary>
    /// <param name="header">The complete KTX 2 header.</param>
    /// <returns>The supported storage scheme.</returns>
    /// <exception cref="NotSupportedException">The supercompression scheme is not supported.</exception>
    /// <exception cref="InvalidDataException">The selected scheme cannot have global data.</exception>
    private static KtxSupercompression ReadScheme(ReadOnlySpan<byte> header)
    {
        var scheme = (KtxSupercompression)BinaryPrimitives.ReadUInt32LittleEndian(header[SchemeOffset..]);
        if (scheme is not (KtxSupercompression.None or KtxSupercompression.Zstandard or KtxSupercompression.Zlib))
        {
            throw new NotSupportedException("Unsupported KTX 2 supercompression scheme.");
        }

        if (BinaryPrimitives.ReadUInt64LittleEndian(header[GlobalDataOffset..]) != 0
            || BinaryPrimitives.ReadUInt64LittleEndian(header[GlobalDataLengthOffset..]) != 0)
        {
            throw new InvalidDataException("This KTX 2 storage scheme cannot have supercompression global data.");
        }

        return scheme;
    }

    /// <summary>Validates the dimensions, counts, and type width of the texture.</summary>
    /// <param name="header">The complete KTX 2 header.</param>
    /// <param name="format">The stored texel format.</param>
    /// <returns>The validated texture shape.</returns>
    /// <exception cref="InvalidDataException">The stored type size does not match the Vulkan format.</exception>
    private static KtxShape ReadShape(ReadOnlySpan<byte> header, KtxPixelFormat format)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(header[TypeSizeOffset..]) != (uint)format.TypeBytes)
        {
            throw new InvalidDataException("KTX 2 vkFormat and typeSize disagree.");
        }

        var levels = BinaryPrimitives.ReadUInt32LittleEndian(header[LevelsOffset..]);
        if (levels == 0 && format.BlockFormat is not null)
        {
            throw new InvalidDataException("Block-compressed KTX 2 textures must store at least one mip level.");
        }

        return KtxShape.Read(
            BinaryPrimitives.ReadUInt32LittleEndian(header[WidthOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(header[HeightOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(header[DepthOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(header[LayersOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(header[FacesOffset..]),
            levels);
    }

    /// <summary>Locates the mandatory data format descriptor after the level index.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="header">The complete KTX 2 header.</param>
    /// <param name="expectedOffset">The end of the level index.</param>
    /// <returns>The bounded descriptor section.</returns>
    /// <exception cref="InvalidDataException">The data format descriptor does not follow the level index.</exception>
    private static ReadOnlySpan<byte> ReadDescriptor(ReadOnlySpan<byte> source, ReadOnlySpan<byte> header, int expectedOffset)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(header[DescriptorOffset..]) != (uint)expectedOffset)
        {
            throw new InvalidDataException("Invalid KTX 2 data format descriptor location.");
        }

        var length = KtxBounds.Index(BinaryPrimitives.ReadUInt32LittleEndian(header[DescriptorLengthOffset..]));
        return KtxBounds.Slice(source, expectedOffset, length);
    }

    /// <summary>Locates the optional key/value section following the descriptor.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="header">The complete KTX 2 header.</param>
    /// <param name="expectedOffset">The end of the preceding descriptor.</param>
    /// <returns>The bounded metadata section, if present.</returns>
    /// <exception cref="InvalidDataException">The metadata offset does not match the file layout.</exception>
    private static ReadOnlySpan<byte> ReadMetadata(ReadOnlySpan<byte> source, ReadOnlySpan<byte> header, int expectedOffset)
    {
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(header[MetadataOffset..]);
        var length = KtxBounds.Index(BinaryPrimitives.ReadUInt32LittleEndian(header[MetadataLengthOffset..]));
        if (offset != (length == 0 ? 0U : (uint)expectedOffset))
        {
            throw new InvalidDataException("Invalid KTX 2 key/value data location.");
        }

        return KtxBounds.Slice(source, expectedOffset, length);
    }

    /// <summary>Validates the physical mipmap order and locates the requested image.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="offset">The offset before the first level's alignment padding.</param>
    /// <param name="shape">The texture shape.</param>
    /// <param name="format">The texel format.</param>
    /// <param name="scheme">The storage scheme.</param>
    /// <param name="selection">The requested mipmap level and subimage.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The selected image location.</returns>
    /// <exception cref="InvalidDataException">The mipmap payload does not match the file length.</exception>
    private static KtxPayload ReadLevels(
        ReadOnlySpan<byte> source,
        int offset,
        KtxShape shape,
        KtxPixelFormat format,
        KtxSupercompression scheme,
        KtxLevelSelection selection,
        CancellationToken token)
    {
        var alignment = scheme == KtxSupercompression.None ? format.MipmapAlignment : 1;
        var result = default(KtxPayload);
        for (var level = shape.Levels - 1; level >= 0; level--)
        {
            token.ThrowIfCancellationRequested();
            var aligned = KtxBounds.Align(offset, alignment);
            KtxBounds.ZeroPadding(source, offset, aligned);
            var size = shape.SizeAt(level);
            var imageLength = KtxBounds.Multiply(format.RowStride(size.Width, false), format.Units(size.Height));
            var expandedLength = KtxBounds.Multiply(imageLength, shape.ImagesAt(level));
            var entry = source[(HeaderLength + (level * LevelEntryLength))..];
            var length = ReadEntry(entry, aligned, expandedLength, scheme);
            offset = KtxBounds.Add(aligned, length);
            if (level != selection.Level)
            {
                continue;
            }

            var imageOffset = KtxBounds.Multiply(imageLength, selection.Image);
            result = scheme == KtxSupercompression.None
                ? KtxPayload.Direct(aligned, imageOffset, imageLength)
                : new(aligned, length, expandedLength, imageOffset, imageLength, scheme);
        }

        if (offset != source.Length)
        {
            throw new InvalidDataException("KTX 2 mip levels do not match file length.");
        }

        return result;
    }

    /// <summary>Validates one level index entry against the texture shape and ordering.</summary>
    /// <param name="entry">The indexed level lengths and offset.</param>
    /// <param name="offset">The expected level location.</param>
    /// <param name="expandedLength">The exact texel storage size when inflated.</param>
    /// <param name="scheme">The storage scheme.</param>
    /// <returns>The stored length of this level.</returns>
    /// <exception cref="InvalidDataException">The mipmap offset or lengths do not match the texture layout.</exception>
    private static int ReadEntry(ReadOnlySpan<byte> entry, int offset, int expandedLength, KtxSupercompression scheme)
    {
        var length = KtxBounds.Index(BinaryPrimitives.ReadUInt64LittleEndian(entry[sizeof(ulong)..]));
        if (BinaryPrimitives.ReadUInt64LittleEndian(entry) != (ulong)offset
            || BinaryPrimitives.ReadUInt64LittleEndian(entry[ExpandedLengthOffset..]) != (ulong)expandedLength
            || length == 0 || (scheme == KtxSupercompression.None && length != expandedLength))
        {
            throw new InvalidDataException("Invalid KTX 2 level index entry.");
        }

        return length;
    }

    /// <summary>Writes the fixed header fields for one KTX 2 image.</summary>
    /// <param name="header">The zero-initialized file header.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="format">The Vulkan format enumerant.</param>
    /// <param name="descriptorLength">The length of the descriptor section.</param>
    private static void WriteHeader(Span<byte> header, ImageSize size, uint format, int descriptorLength)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(header[VulkanFormatOffset..], format);
        BinaryPrimitives.WriteUInt32LittleEndian(header[TypeSizeOffset..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header[WidthOffset..], (uint)size.Width);
        BinaryPrimitives.WriteUInt32LittleEndian(header[HeightOffset..], (uint)size.Height);
        BinaryPrimitives.WriteUInt32LittleEndian(header[FacesOffset..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header[LevelsOffset..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header[DescriptorOffset..], OutputDescriptorOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(header[DescriptorLengthOffset..], (uint)descriptorLength);
        BinaryPrimitives.WriteUInt32LittleEndian(header[MetadataOffset..], (uint)(OutputDescriptorOffset + descriptorLength));
        BinaryPrimitives.WriteUInt32LittleEndian(header[MetadataLengthOffset..], OutputMetadataLength);
    }
}
