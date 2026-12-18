// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>Reads or writes the directory of a standalone Windows icon or cursor file.</summary>
internal static class WindowsIconDirectory
{
    /// <summary>The type word for icon files.</summary>
    internal const ushort IconType = 1;

    /// <summary>The type word for cursor files.</summary>
    internal const ushort CursorType = 2;

    /// <summary>The byte offset of the payload in a file with one directory entry.</summary>
    internal const int SingleImageOffset = HeaderLength + EntryLength;

    /// <summary>The dimension encoded as a zero width or height.</summary>
    internal const int ExtendedDimension = 256;

    /// <summary>The offset of the directory entry count.</summary>
    private const int CountOffset = 4;

    /// <summary>The size of the fixed header in bytes.</summary>
    private const int HeaderLength = CountOffset + sizeof(ushort);

    /// <summary>The size of a directory entry in bytes.</summary>
    private const int EntryLength = 16;

    /// <summary>The first type-specific word's byte offset within a directory entry.</summary>
    private const int Value1Offset = 4;

    /// <summary>The second type-specific word's byte offset within a directory entry.</summary>
    private const int Value2Offset = 6;

    /// <summary>The payload length's byte offset within a directory entry.</summary>
    private const int LengthOffset = 8;

    /// <summary>The payload pointer's byte offset within a directory entry.</summary>
    private const int OffsetOffset = 12;

    /// <summary>Writes an ICO or CUR directory pointing to one 32-bit bitmap payload.</summary>
    /// <param name="destination">The cleared header and directory entry at the start of the output.</param>
    /// <param name="size">The visible dimensions from 1 to 256 pixels.</param>
    /// <param name="fields">The file type and its two directory words.</param>
    /// <param name="payloadLength">The byte length of the bitmap header and its rows.</param>
    internal static void WriteSingleEntry(Span<byte> destination, ImageSize size, WindowsIconDirectoryFields fields, int payloadLength)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(destination[sizeof(ushort)..], fields.Type);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[CountOffset..], 1);
        var entry = destination[HeaderLength..];
        entry[0] = size.Width == ExtendedDimension ? (byte)0 : (byte)size.Width;
        entry[1] = size.Height == ExtendedDimension ? (byte)0 : (byte)size.Height;
        BinaryPrimitives.WriteUInt16LittleEndian(entry[Value1Offset..], fields.Value1);
        BinaryPrimitives.WriteUInt16LittleEndian(entry[Value2Offset..], fields.Value2);
        BinaryPrimitives.WriteInt32LittleEndian(entry[LengthOffset..], payloadLength);
        BinaryPrimitives.WriteInt32LittleEndian(entry[OffsetOffset..], SingleImageOffset);
    }

    /// <summary>Recognises a Windows image by its header and the first bounded payload.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="type">The expected type word.</param>
    /// <returns>Whether the input is a plausible icon or cursor of the expected type.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source, ushort type)
    {
        if (source.Length < CountOffset || !HasSignature(source, type))
        {
            return false;
        }

        // The first four bytes of a non-indexed TGA can also be a CUR signature.
        if (type == IconType)
        {
            return true;
        }

        if (source.Length < HeaderLength)
        {
            return false;
        }

        var count = BinaryPrimitives.ReadUInt16LittleEndian(source[CountOffset..]);
        return count != 0 && count <= (source.Length - HeaderLength) / EntryLength
            && TryReadPayload(source.Slice(HeaderLength, EntryLength), source.Length, HeaderLength + (count * EntryLength), out _, out _);
    }

    /// <summary>Checks that the directory is present and reports the number of images.</summary>
    /// <param name="source">The complete file.</param>
    /// <param name="type">The expected type word.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The positive entry count.</returns>
    /// <exception cref="InvalidDataException">The file has no complete directory.</exception>
    internal static int ReadCount(ReadOnlySpan<byte> source, ushort type, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < HeaderLength || !HasSignature(source, type))
        {
            throw new InvalidDataException("The Windows image directory header is invalid.");
        }

        var count = BinaryPrimitives.ReadUInt16LittleEndian(source[CountOffset..]);
        if (count == 0 || count > (source.Length - HeaderLength) / EntryLength)
        {
            throw new InvalidDataException("The Windows image directory has a missing or truncated entry table.");
        }

        return count;
    }

    /// <summary>Reads an indexed entry and checks that its payload fits in the file.</summary>
    /// <param name="source">The complete file.</param>
    /// <param name="type">The expected type word.</param>
    /// <param name="index">The zero-based image index.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The directory entry.</returns>
    internal static WindowsIconEntry ReadEntry(ReadOnlySpan<byte> source, ushort type, int index, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var count = ReadCount(source, type, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, count);
        return ReadEntryAt(source, index, HeaderLength + (count * EntryLength));
    }

    /// <summary>Selects the largest frame by pixel count, preferring higher bit depth for icons.</summary>
    /// <param name="source">The complete file.</param>
    /// <param name="type">The expected type word.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The first entry with the best rank.</returns>
    internal static WindowsIconEntry SelectLargest(ReadOnlySpan<byte> source, ushort type, CancellationToken cancellationToken)
    {
        var count = ReadCount(source, type, cancellationToken);
        var directoryEnd = HeaderLength + (count * EntryLength);
        var best = ReadEntryAt(source, 0, directoryEnd);
        var bestRank = Rank(best, type);
        for (var index = 1; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = ReadEntryAt(source, index, directoryEnd);
            var rank = Rank(candidate, type);
            if (rank <= bestRank)
            {
                continue;
            }

            best = candidate;
            bestRank = rank;
        }

        return best;
    }

    /// <summary>Checks the reserved and type words without reading directory entries.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="type">The expected type word.</param>
    /// <returns>Whether the prefix contains the expected type.</returns>
    private static bool HasSignature(ReadOnlySpan<byte> source, ushort type) =>
        BinaryPrimitives.ReadUInt16LittleEndian(source) == 0
        && BinaryPrimitives.ReadUInt16LittleEndian(source[sizeof(ushort)..]) == type;

    /// <summary>Ranks frames by area, then by the ICO bit-depth field.</summary>
    /// <param name="entry">The frame being ranked.</param>
    /// <param name="type">The file's type word.</param>
    /// <returns>The rank, with larger values preferred.</returns>
    private static long Rank(WindowsIconEntry entry, ushort type) =>
        ((long)entry.Size.Width * entry.Size.Height * (ushort.MaxValue + 1L)) + (type == IconType ? entry.Value2 : 0);

    /// <summary>Reads an entry from a table whose full extent has been validated.</summary>
    /// <param name="source">The complete file.</param>
    /// <param name="index">The image index within the checked directory.</param>
    /// <param name="directoryEnd">The first byte beyond the directory.</param>
    /// <returns>The bounded entry.</returns>
    /// <exception cref="InvalidDataException">The entry is reserved or points outside of the image data area.</exception>
    private static WindowsIconEntry ReadEntryAt(ReadOnlySpan<byte> source, int index, int directoryEnd)
    {
        var entry = source.Slice(HeaderLength + (index * EntryLength), EntryLength);
        if (!TryReadPayload(entry, source.Length, directoryEnd, out var offset, out var length))
        {
            throw new InvalidDataException("A Windows image directory entry has an invalid payload range or reserved byte.");
        }

        var size = new ImageSize(entry[0] == 0 ? ExtendedDimension : entry[0], entry[1] == 0 ? ExtendedDimension : entry[1]);
        return new(
            size,
            BinaryPrimitives.ReadUInt16LittleEndian(entry[Value1Offset..]),
            BinaryPrimitives.ReadUInt16LittleEndian(entry[Value2Offset..]),
            offset,
            length);
    }

    /// <summary>Reads a frame range and checks it against the directory and file boundaries.</summary>
    /// <param name="entry">The complete directory entry.</param>
    /// <param name="fileLength">The encoded file length.</param>
    /// <param name="directoryEnd">The first byte after the directory.</param>
    /// <param name="offset">Receives the payload offset.</param>
    /// <param name="length">Receives the payload length.</param>
    /// <returns>Whether the entry has a non-empty, bounded payload.</returns>
    private static bool TryReadPayload(ReadOnlySpan<byte> entry, int fileLength, int directoryEnd, out int offset, out int length)
    {
        const int ReservedOffset = 3;
        offset = BinaryPrimitives.ReadInt32LittleEndian(entry[OffsetOffset..]);
        length = BinaryPrimitives.ReadInt32LittleEndian(entry[LengthOffset..]);
        return entry[ReservedOffset] == 0 && offset >= directoryEnd && offset <= fileLength
            && length > 0 && length <= fileLength - offset;
    }
}
