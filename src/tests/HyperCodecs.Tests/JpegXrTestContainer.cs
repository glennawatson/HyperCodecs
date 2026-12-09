// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Writes JPEG XR files with a directory the tests choose.</summary>
internal static class JpegXrTestContainer
{
    /// <summary>The offset of the pixel format identifier.</summary>
    internal const int FormatOffset = 8;

    /// <summary>The offset of the image directory.</summary>
    internal const int DirectoryOffset = 24;

    /// <summary>The size of the file header.</summary>
    internal const int HeaderBytes = 8;

    /// <summary>The size of a pixel format identifier.</summary>
    internal const int FormatBytes = 16;

    /// <summary>The size of one directory entry.</summary>
    private const int EntryBytes = 12;

    /// <summary>The size of the entry count.</summary>
    private const int CountBytes = 2;

    /// <summary>The size of the next directory pointer.</summary>
    private const int NextBytes = 4;

    /// <summary>The offset of the version byte.</summary>
    private const int VersionOffset = 3;

    /// <summary>The offset of the directory pointer.</summary>
    private const int PointerOffset = 4;

    /// <summary>The offset of an entry's count.</summary>
    private const int EntryCountOffset = 4;

    /// <summary>The offset of an entry's value.</summary>
    private const int EntryValueOffset = 8;

    /// <summary>The offset of an entry's type.</summary>
    private const int EntryTypeOffset = 2;

    /// <summary>The file signature and version.</summary>
    private static readonly byte[] Signature = [0x49, 0x49, 0xBC, 0x01];

    /// <summary>Gets the offset of the data after a directory with the given number of entries.</summary>
    /// <param name="entryCount">The number of entries.</param>
    /// <returns>The data offset.</returns>
    internal static int DataOffset(int entryCount) => DirectoryOffset + CountBytes + (entryCount * EntryBytes) + NextBytes;

    /// <summary>Writes a file.</summary>
    /// <param name="entries">The directory entries.</param>
    /// <param name="format">The pixel format identifier.</param>
    /// <param name="data">The bytes after the directory.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] Build(ReadOnlySpan<JpegXrDirectoryEntry> entries, ReadOnlySpan<byte> format, ReadOnlySpan<byte> data)
    {
        var file = new byte[DataOffset(entries.Length) + data.Length];
        Signature.CopyTo(file, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(PointerOffset), DirectoryOffset);
        format.CopyTo(file.AsSpan(FormatOffset));
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(DirectoryOffset), (ushort)entries.Length);
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = file.AsSpan(DirectoryOffset + CountBytes + (index * EntryBytes));
            BinaryPrimitives.WriteUInt16LittleEndian(entry, entries[index].Tag);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[EntryTypeOffset..], entries[index].Type);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[EntryCountOffset..], entries[index].Count);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[EntryValueOffset..], entries[index].Value);
        }

        data.CopyTo(file.AsSpan(DataOffset(entries.Length)));
        return file;
    }

    /// <summary>Sets the version byte of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="version">The version.</param>
    internal static void SetVersion(byte[] file, byte version) => file[VersionOffset] = version;

    /// <summary>Sets the directory pointer of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="offset">The pointer.</param>
    internal static void SetDirectoryOffset(byte[] file, uint offset) => BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(PointerOffset), offset);

    /// <summary>Sets the entry count of the directory.</summary>
    /// <param name="file">The file.</param>
    /// <param name="count">The count.</param>
    internal static void SetEntryCount(byte[] file, ushort count) => BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(DirectoryOffset), count);
}
