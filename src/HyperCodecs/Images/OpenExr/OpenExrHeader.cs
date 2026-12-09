// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.OpenExr;

/// <summary>The framing and attributes of a single OpenEXR image.</summary>
/// <param name="Size">The size of the data window.</param>
/// <param name="Top">The first scanline coordinate in the data window.</param>
/// <param name="Channels">The channel offsets and sample types.</param>
/// <param name="Compression">The file's declared compression method.</param>
/// <param name="TileSize">The declared tile dimensions, or an empty size for scanline images.</param>
/// <param name="OffsetTable">The byte offset of the first chunk-table entry.</param>
internal readonly record struct OpenExrHeader(
    ImageSize Size,
    int Top,
    OpenExrChannels Channels,
    OpenExrCompression Compression,
    ImageSize TileSize,
    int OffsetTable)
{
    /// <summary>The OpenEXR magic number.</summary>
    internal const uint Magic = 0x01312F76;

    /// <summary>The file version accepted by this reader.</summary>
    internal const uint Version = 2;

    /// <summary>The version bits.</summary>
    private const uint VersionMask = 0xFF;

    /// <summary>Identifies a single tiled image.</summary>
    private const uint TiledFlag = 0x200;

    /// <summary>Allows names up to 255 bytes.</summary>
    private const uint LongNameFlag = 0x400;

    /// <summary>The name limit without the long-name flag.</summary>
    private const int ShortNameLength = 31;

    /// <summary>The name limit with the long-name flag.</summary>
    private const int LongNameLength = 255;

    /// <summary>The number of coordinates in a data window.</summary>
    private const int WindowCoordinates = 4;

    /// <summary>Checks the magic without reading the header.</summary>
    /// <param name="source">The encoded bytes.</param>
    /// <returns>Whether the bytes begin with the OpenEXR magic.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32LittleEndian(source) == Magic;

    /// <summary>Reads the data window, channel list and chunk layout.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels header and channel parsing.</param>
    /// <returns>The parsed header.</returns>
    /// <exception cref="InvalidDataException">The header is incomplete or inconsistent.</exception>
    /// <exception cref="NotSupportedException">The version, flags or tile levels are unsupported.</exception>
    internal static OpenExrHeader Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var reader = new OpenExrReader(source);
        var flags = ReadVersion(ref reader);
        var tiled = (flags & TiledFlag) != 0;
        var nameLength = (flags & LongNameFlag) != 0 ? LongNameLength : ShortNameLength;
        var header = default(OpenExrHeader) with { Compression = OpenExrCompression.Missing };
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = reader.ReadName(nameLength);
            if (name.IsEmpty)
            {
                break;
            }

            var type = reader.ReadName(nameLength);
            var value = reader.ReadBytes(reader.ReadInt32());
            header = SetAttribute(header, name, type, value, nameLength, tiled, cancellationToken);
        }

        if (header.Size.Width == 0
            || header.Channels.BytesPerPixel == 0
            || header.Compression == OpenExrCompression.Missing
            || (tiled && header.TileSize.Width == 0))
        {
            throw new InvalidDataException("Missing OpenEXR pixel attributes.");
        }

        return header with { OffsetTable = source.Length - reader.Remaining.Length };
    }

    /// <summary>Validates the magic, version and supported flags.</summary>
    /// <param name="reader">A reader at the start of the file.</param>
    /// <returns>The supported version flags.</returns>
    /// <exception cref="InvalidDataException">The magic is incorrect.</exception>
    /// <exception cref="NotSupportedException">The version is unsupported, or the file is multipart or deep.</exception>
    private static uint ReadVersion(ref OpenExrReader reader)
    {
        if ((uint)reader.ReadInt32() != Magic)
        {
            throw new InvalidDataException("Invalid OpenEXR magic.");
        }

        var version = (uint)reader.ReadInt32();
        if ((version & VersionMask) != Version || (version & ~(VersionMask | TiledFlag | LongNameFlag)) != 0)
        {
            throw new NotSupportedException("Only version 2 OpenEXR single-part, flat images are supported.");
        }

        return version;
    }

    /// <summary>Applies attributes that determine the stored pixel layout.</summary>
    /// <param name="header">The values parsed so far.</param>
    /// <param name="name">The attribute name.</param>
    /// <param name="type">The attribute type name.</param>
    /// <param name="value">The complete attribute payload.</param>
    /// <param name="nameLength">The name limit for the channel list.</param>
    /// <param name="tiled">Whether the image uses tiles.</param>
    /// <param name="cancellationToken">Cancels channel parsing.</param>
    /// <returns>The updated pixel layout.</returns>
    /// <exception cref="InvalidDataException">An attribute has an invalid type or length, or repeats.</exception>
    private static OpenExrHeader SetAttribute(
        in OpenExrHeader header,
        ReadOnlySpan<byte> name,
        ReadOnlySpan<byte> type,
        ReadOnlySpan<byte> value,
        int nameLength,
        bool tiled,
        CancellationToken cancellationToken)
    {
        if (name.SequenceEqual("channels"u8))
        {
            ValidateAttribute(header.Channels.BytesPerPixel != 0, type, "chlist"u8, value.Length, value.Length);
            return header with { Channels = OpenExrChannels.Read(value, nameLength, cancellationToken) };
        }

        if (name.SequenceEqual("dataWindow"u8))
        {
            ValidateAttribute(header.Size.Width != 0, type, "box2i"u8, value.Length, sizeof(int) * WindowCoordinates);
            return WithWindow(header, value);
        }

        if (name.SequenceEqual("compression"u8))
        {
            ValidateAttribute(header.Compression != OpenExrCompression.Missing, type, "compression"u8, value.Length, sizeof(byte));
            return header with { Compression = (OpenExrCompression)value[0] };
        }

        if (tiled && name.SequenceEqual("tiles"u8))
        {
            ValidateAttribute(header.TileSize.Width != 0, type, "tiledesc"u8, value.Length, (sizeof(uint) * sizeof(ushort)) + sizeof(byte));
            return header with { TileSize = ReadTileSize(value) };
        }

        return header;
    }

    /// <summary>Checks the type, length and uniqueness of a layout attribute.</summary>
    /// <param name="duplicate">Whether the attribute appeared earlier.</param>
    /// <param name="type">The encoded type name.</param>
    /// <param name="expectedType">The required type name.</param>
    /// <param name="length">The encoded payload length.</param>
    /// <param name="expectedLength">The required length, or the encoded length for variable-size values.</param>
    /// <exception cref="InvalidDataException">The attribute is invalid or repeats.</exception>
    private static void ValidateAttribute(bool duplicate, ReadOnlySpan<byte> type, ReadOnlySpan<byte> expectedType, int length, int expectedLength)
    {
        if (duplicate || length != expectedLength || !type.SequenceEqual(expectedType))
        {
            throw new InvalidDataException("Invalid or duplicate OpenEXR pixel attribute.");
        }
    }

    /// <summary>Calculates the data-window extent from inclusive coordinates.</summary>
    /// <param name="header">The values parsed so far.</param>
    /// <param name="value">The four signed coordinates.</param>
    /// <returns>The updated data-window dimensions and origin.</returns>
    /// <exception cref="InvalidDataException">The data window is empty or too large.</exception>
    private static OpenExrHeader WithWindow(in OpenExrHeader header, ReadOnlySpan<byte> value)
    {
        var reader = new OpenExrReader(value);
        var left = reader.ReadInt32();
        var top = reader.ReadInt32();
        var width = (long)reader.ReadInt32() - left + 1;
        var height = (long)reader.ReadInt32() - top + 1;
        if (width <= 0 || height <= 0 || width > int.MaxValue || height > int.MaxValue)
        {
            throw new InvalidDataException("Invalid OpenEXR data window.");
        }

        var size = new ImageSize((int)width, (int)height);
        _ = size.RedGreenBlueAlphaByteCount;
        return header with { Size = size, Top = top };
    }

    /// <summary>Reads the dimensions of a level-zero tile.</summary>
    /// <param name="value">The two dimensions and the level-mode byte.</param>
    /// <returns>The maximum tile dimensions.</returns>
    /// <exception cref="InvalidDataException">The tile dimensions are invalid.</exception>
    /// <exception cref="NotSupportedException">The image has multiple tile resolution levels.</exception>
    private static ImageSize ReadTileSize(ReadOnlySpan<byte> value)
    {
        const byte LevelMask = 0x0F;
        if ((value[^1] & LevelMask) != 0)
        {
            throw new NotSupportedException("OpenEXR mipmap and ripmap tiles are unsupported.");
        }

        var width = BinaryPrimitives.ReadUInt32LittleEndian(value);
        var height = BinaryPrimitives.ReadUInt32LittleEndian(value[sizeof(uint)..]);
        if (width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
        {
            throw new InvalidDataException("Invalid OpenEXR tile dimensions.");
        }

        return new((int)width, (int)height);
    }
}
