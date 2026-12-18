// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegXr;

/// <summary>Writes the Annex A directory and T.832 header for one opaque spatial DC-only tile.</summary>
internal static class JpegXrEncoderHeader
{
    /// <summary>Bounds the combined wrapper, image plane and tile headers.</summary>
    internal const int MaximumHeaderBytes = CodestreamOffset + CodestreamPrefixBytes + (sizeof(uint) + sizeof(uint)) + CodestreamSuffixBytes;

    /// <summary>The width of the Annex A file signature and first directory pointer.</summary>
    private const int FileHeaderBytes = 8;

    /// <summary>The size of the RGB pixel format UUID.</summary>
    private const int PixelFormatBytes = 16;

    /// <summary>The offset of the first directory after the format UUID.</summary>
    private const int DirectoryOffset = FileHeaderBytes + PixelFormatBytes;

    /// <summary>The number of tags in this encoder's directory.</summary>
    private const ushort DirectoryEntries = 6;

    /// <summary>The width of a single Annex A tag entry.</summary>
    private const int EntryBytes = 12;

    /// <summary>The inline value offset after an entry's tag, type and count.</summary>
    private const int EntryValueOffset = 8;

    /// <summary>The codestream start after the directory and the zero next-directory pointer.</summary>
    private const int CodestreamOffset = DirectoryOffset + sizeof(ushort) + (DirectoryEntries * EntryBytes) + sizeof(uint);

    /// <summary>The IMAGE_BYTE_COUNT entry index after format, width, height and codestream offset.</summary>
    private const int CodestreamLengthEntry = 4;

    /// <summary>The width of the signature and flags preceding image dimensions.</summary>
    private const int CodestreamPrefixBytes = 12;

    /// <summary>The width of the average plane options, empty profile length and tile marker.</summary>
    private const int CodestreamSuffixBytes = 10;

    /// <summary>The largest dimension representable as a short dimension minus one.</summary>
    private const int MaximumShortDimension = ushort.MaxValue + 1;

    /// <summary>The short dimensions flag within the codestream prefix.</summary>
    private const int ShortFlagOffset = 10;

    /// <summary>The value of the flag selecting two-byte dimensions.</summary>
    private const byte ShortDimensionFlag = 0x80;

    /// <summary>The directory field type for a byte array or scalar byte.</summary>
    private const ushort ByteField = 1;

    /// <summary>The directory field type for a 32-bit unsigned value.</summary>
    private const ushort LongField = 4;

    /// <summary>The directory tag holding the RGB UUID address.</summary>
    private const ushort PixelFormatTag = 0xBC01;

    /// <summary>The directory tag holding the stored width.</summary>
    private const ushort WidthTag = 0xBC80;

    /// <summary>The directory tag holding the stored height.</summary>
    private const ushort HeightTag = 0xBC81;

    /// <summary>The directory tag holding the primary codestream address.</summary>
    private const ushort ImageOffsetTag = 0xBCC0;

    /// <summary>The directory tag holding the exact primary codestream length.</summary>
    private const ushort ImageLengthTag = 0xBCC1;

    /// <summary>The directory tag holding the primary plane's frequency band selection.</summary>
    private const ushort ImageBandPresenceTag = 0xBCC4;

    /// <summary>The band presence value for a stream carrying only average coefficients.</summary>
    private const uint ConstantCoefficientsOnly = 3;

    /// <summary>Gets the little-endian JPEG XR file signature and container version.</summary>
    private static ReadOnlySpan<byte> FileSignature => [0x49, 0x49, 0xBC, 0x01];

    /// <summary>Gets the Annex A format identifier for packed unsigned 8-bit RGB.</summary>
    private static ReadOnlySpan<byte> PixelFormat => [0x24, 0xC3, 0xDD, 0x6F, 0x03, 0x4E, 0xFE, 0x4B, 0xB1, 0x85, 0x3D, 0x77, 0x76, 0x8D, 0xC9, 0x0D];

    /// <summary>Gets the T.832 signature, version, spatial flags and unsigned 8-bit RGB format.</summary>
    private static ReadOnlySpan<byte> CodestreamPrefix => [0x57, 0x4D, 0x50, 0x48, 0x4F, 0x54, 0x4F, 0x00, 0x11, 0x00, 0x00, 0x71];

    /// <summary>Gets the YUV444 DC-only plane, empty profile data and spatial tile marker.</summary>
    private static ReadOnlySpan<byte> CodestreamSuffix =>
    [
        0x63, 0x00, 0x80, 0x00, // Unscaled average, with all components using quantizer zero.
        0x00, 0x00, // No profile extension bytes.
        0x00, 0x00, 0x01, 0x00, // Spatial tile marker and arbitrary byte.
    ];

    /// <summary>Writes the preamble and returns the start of the entropy payload.</summary>
    /// <param name="destination">The reserved file buffer with room for the longest header.</param>
    /// <param name="size">The image dimensions before macroblock padding.</param>
    /// <returns>The entropy payload's byte offset in the file.</returns>
    internal static int Write(Span<byte> destination, ImageSize size)
    {
        WriteDirectory(destination, size);
        var stream = destination[CodestreamOffset..];
        CodestreamPrefix.CopyTo(stream);
        var dimensions = stream[CodestreamPrefixBytes..];
        var dimensionBytes = WriteDimensions(dimensions, size);
        if (dimensionBytes == sizeof(ushort) + sizeof(ushort))
        {
            stream[ShortFlagOffset] = ShortDimensionFlag;
        }

        CodestreamSuffix.CopyTo(dimensions[dimensionBytes..]);
        return CodestreamOffset + CodestreamPrefixBytes + dimensionBytes + CodestreamSuffixBytes;
    }

    /// <summary>Sets IMAGE_BYTE_COUNT before the caller commits the completed file to its writer.</summary>
    /// <param name="destination">The reserved file buffer.</param>
    /// <param name="length">The number of written bytes, including the wrapper.</param>
    internal static void SetLength(Span<byte> destination, int length)
    {
        const int countOffset = DirectoryOffset + sizeof(ushort) + (CodestreamLengthEntry * EntryBytes) + EntryValueOffset;
        BinaryPrimitives.WriteUInt32LittleEndian(destination[countOffset..], (uint)(length - CodestreamOffset));
    }

    /// <summary>Writes the Annex A file header, format identifier and directory in tag order.</summary>
    /// <param name="destination">The reserved file buffer.</param>
    /// <param name="size">The stored width and height.</param>
    private static void WriteDirectory(Span<byte> destination, ImageSize size)
    {
        FileSignature.CopyTo(destination);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[sizeof(uint)..], DirectoryOffset);
        PixelFormat.CopyTo(destination[FileHeaderBytes..]);
        var directory = destination[DirectoryOffset..];
        BinaryPrimitives.WriteUInt16LittleEndian(directory, DirectoryEntries);
        var entries = directory[sizeof(ushort)..];
        entries = WriteEntry(entries, PixelFormatTag, ByteField, PixelFormatBytes, FileHeaderBytes);
        entries = WriteEntry(entries, WidthTag, LongField, 1, (uint)size.Width);
        entries = WriteEntry(entries, HeightTag, LongField, 1, (uint)size.Height);
        entries = WriteEntry(entries, ImageOffsetTag, LongField, 1, CodestreamOffset);
        entries = WriteEntry(entries, ImageLengthTag, LongField, 1, 0);
        entries = WriteEntry(entries, ImageBandPresenceTag, ByteField, 1, ConstantCoefficientsOnly);
        BinaryPrimitives.WriteUInt32LittleEndian(entries, 0);
    }

    /// <summary>Writes one Annex A entry holding a scalar or an offset.</summary>
    /// <param name="destination">The remaining directory bytes.</param>
    /// <param name="tag">The entry's tag identifier.</param>
    /// <param name="type">The stored element type.</param>
    /// <param name="count">The element count.</param>
    /// <param name="value">The inline value or byte offset.</param>
    /// <returns>The directory span after this entry.</returns>
    private static Span<byte> WriteEntry(Span<byte> destination, ushort tag, ushort type, uint count, uint value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(destination, tag);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[sizeof(ushort)..], type);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[sizeof(uint)..], count);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[EntryValueOffset..], value);
        return destination[EntryBytes..];
    }

    /// <summary>Writes the two dimensions minus one in the smallest legal codestream representation.</summary>
    /// <param name="destination">The bytes after the codestream flags.</param>
    /// <param name="size">The stored dimensions in pixels.</param>
    /// <returns>The number of bytes used by both dimension fields.</returns>
    private static int WriteDimensions(Span<byte> destination, ImageSize size)
    {
        if (size.Width <= MaximumShortDimension && size.Height <= MaximumShortDimension)
        {
            BinaryPrimitives.WriteUInt16BigEndian(destination, (ushort)(size.Width - 1));
            BinaryPrimitives.WriteUInt16BigEndian(destination[sizeof(ushort)..], (ushort)(size.Height - 1));
            return sizeof(ushort) + sizeof(ushort);
        }

        BinaryPrimitives.WriteUInt32BigEndian(destination, (uint)(size.Width - 1));
        BinaryPrimitives.WriteUInt32BigEndian(destination[sizeof(uint)..], (uint)(size.Height - 1));
        return sizeof(uint) + sizeof(uint);
    }
}
