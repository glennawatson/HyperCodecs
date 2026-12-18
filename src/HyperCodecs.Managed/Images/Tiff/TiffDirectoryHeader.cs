// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Tiff;

/// <summary>The byte order and directory layout of a TIFF file.</summary>
/// <param name="LittleEndian">Whether the file stores the least significant byte first.</param>
/// <param name="IsBigTiff">Whether offsets and field counts use 64 bits.</param>
/// <param name="FirstDirectoryOffset">The first page's directory offset.</param>
internal readonly record struct TiffDirectoryHeader(bool LittleEndian, bool IsBigTiff, ulong FirstDirectoryOffset)
{
    /// <summary>The length of a classic TIFF directory entry.</summary>
    private const int ClassicEntrySize = 12;

    /// <summary>The length of a BigTIFF directory entry.</summary>
    private const int BigEntrySize = 20;

    /// <summary>Gets the byte width of a directory entry count.</summary>
    internal int DirectoryCountSize => IsBigTiff ? sizeof(ulong) : sizeof(ushort);

    /// <summary>Gets the byte width of a directory entry.</summary>
    internal int EntrySize => IsBigTiff ? BigEntrySize : ClassicEntrySize;

    /// <summary>Gets the byte width of file offsets and inline value slots.</summary>
    internal int OffsetSize => IsBigTiff ? sizeof(ulong) : sizeof(uint);

    /// <summary>Reads an unsigned 16-bit value in file order.</summary>
    /// <param name="source">Bytes starting at the value.</param>
    /// <returns>The value.</returns>
    internal ushort ReadUInt16(ReadOnlySpan<byte> source) => LittleEndian
        ? BinaryPrimitives.ReadUInt16LittleEndian(source)
        : BinaryPrimitives.ReadUInt16BigEndian(source);

    /// <summary>Reads an unsigned 32-bit value in file order.</summary>
    /// <param name="source">Bytes starting at the value.</param>
    /// <returns>The value.</returns>
    internal uint ReadUInt32(ReadOnlySpan<byte> source) => LittleEndian
        ? BinaryPrimitives.ReadUInt32LittleEndian(source)
        : BinaryPrimitives.ReadUInt32BigEndian(source);

    /// <summary>Reads an unsigned 64-bit value in file order.</summary>
    /// <param name="source">Bytes starting at the value.</param>
    /// <returns>The value.</returns>
    internal ulong ReadUInt64(ReadOnlySpan<byte> source) => LittleEndian
        ? BinaryPrimitives.ReadUInt64LittleEndian(source)
        : BinaryPrimitives.ReadUInt64BigEndian(source);

    /// <summary>Reads a file offset or field count from its 32-bit or 64-bit slot.</summary>
    /// <param name="source">Bytes starting at the slot.</param>
    /// <returns>The unsigned offset or count.</returns>
    internal ulong ReadOffset(ReadOnlySpan<byte> source) => IsBigTiff ? ReadUInt64(source) : ReadUInt32(source);
}
