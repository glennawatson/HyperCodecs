// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Writes classic TIFF and BigTIFF files from directory entries, so that tests can describe a field without hand-placing its bytes.</summary>
internal static class TiffTestFile
{
    /// <summary>The length of the classic file header.</summary>
    internal const int HeaderBytes = 8;

    /// <summary>The length of the BigTIFF file header.</summary>
    internal const int BigHeaderBytes = 16;

    /// <summary>The offset of the data that the directories of a classic file describe, which follows the header.</summary>
    internal const uint DataOffset = HeaderBytes;

    /// <summary>The offset of the data that the directories of a BigTIFF file describe, which follows the header.</summary>
    internal const uint BigDataOffset = BigHeaderBytes;

    /// <summary>The length of a classic directory entry.</summary>
    private const int EntryBytes = 12;

    /// <summary>The length of a BigTIFF directory entry.</summary>
    private const int BigEntryBytes = 20;

    /// <summary>The number of values in a rational.</summary>
    private const int RationalValues = 2;

    /// <summary>The magic number of a classic TIFF file.</summary>
    private const ushort Magic = 42;

    /// <summary>The magic number of a BigTIFF file.</summary>
    private const ushort BigMagic = 43;

    /// <summary>Builds a classic file whose directories follow its data.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="data">The bytes placed straight after the header.</param>
    /// <param name="directories">The directories in page order; entries are sorted by tag.</param>
    /// <returns>The file.</returns>
    internal static byte[] Build(bool littleEndian, ReadOnlySpan<byte> data, IReadOnlyList<IReadOnlyList<TiffTestEntry>> directories) =>
        Build(littleEndian, false, data, directories);

    /// <summary>Builds a BigTIFF file whose directories follow its data.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="data">The bytes placed straight after the header.</param>
    /// <param name="directories">The directories in page order; entries are sorted by tag.</param>
    /// <returns>The file.</returns>
    internal static byte[] BuildBig(bool littleEndian, ReadOnlySpan<byte> data, IReadOnlyList<IReadOnlyList<TiffTestEntry>> directories) =>
        Build(littleEndian, true, data, directories);

    /// <summary>Builds a file whose directories follow its data.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="big">Whether to write a BigTIFF file.</param>
    /// <param name="data">The bytes placed straight after the header.</param>
    /// <param name="directories">The directories in page order; entries are sorted by tag.</param>
    /// <returns>The file.</returns>
    private static byte[] Build(bool littleEndian, bool big, ReadOnlySpan<byte> data, IReadOnlyList<IReadOnlyList<TiffTestEntry>> directories)
    {
        var file = new List<byte>(HeaderBytes);
        file.AddRange(littleEndian ? "II"u8.ToArray() : "MM"u8.ToArray());
        file.AddRange(Short(littleEndian, big ? BigMagic : Magic));
        if (big)
        {
            file.AddRange(Short(littleEndian, sizeof(ulong)));
            file.AddRange(Short(littleEndian, 0));
        }

        var pointerOffset = big ? HeaderBytes : sizeof(uint);
        file.AddRange(new byte[big ? sizeof(ulong) : sizeof(uint)]);
        file.AddRange(data.ToArray());
        PadToEven(file);
        for (var index = 0; index < directories.Count; index++)
        {
            if (index == 0)
            {
                Overwrite(file, pointerOffset, Offset(littleEndian, big, (ulong)file.Count));
            }

            WriteDirectory(file, littleEndian, big, directories[index], index + 1 < directories.Count);
        }

        return [.. file];
    }

    /// <summary>Writes one directory, its out-of-line values and its link.</summary>
    /// <param name="file">The file so far.</param>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="big">Whether to write BigTIFF entries.</param>
    /// <param name="entries">The entries of the directory.</param>
    /// <param name="hasNext">Whether another directory follows.</param>
    private static void WriteDirectory(List<byte> file, bool littleEndian, bool big, IReadOnlyList<TiffTestEntry> entries, bool hasNext)
    {
        var offsetBytes = big ? sizeof(ulong) : sizeof(uint);
        var entryBytes = big ? BigEntryBytes : EntryBytes;
        var countBytes = big ? sizeof(ulong) : sizeof(ushort);
        var sorted = entries.OrderBy(static entry => entry.Tag).ToArray();
        var tableEnd = file.Count + countBytes + (sorted.Length * entryBytes) + offsetBytes;
        var outOfLine = new List<byte>();
        file.AddRange(big ? Long8(littleEndian, (ulong)sorted.Length) : Short(littleEndian, (ushort)sorted.Length));
        foreach (var entry in sorted)
        {
            var payload = Encode(entry, littleEndian);
            var count = (ulong)(entry.Type == TiffTestEntry.RationalType ? entry.Values.Count / RationalValues : entry.Values.Count);
            file.AddRange(Short(littleEndian, entry.Tag));
            file.AddRange(Short(littleEndian, entry.Type));
            file.AddRange(Offset(littleEndian, big, count));
            if (payload.Length <= offsetBytes)
            {
                file.AddRange(payload);
                file.AddRange(new byte[offsetBytes - payload.Length]);
                continue;
            }

            file.AddRange(Offset(littleEndian, big, (ulong)(tableEnd + outOfLine.Count)));
            outOfLine.AddRange(payload);
            if ((outOfLine.Count & 1) != 0)
            {
                outOfLine.Add(0);
            }
        }

        file.AddRange(Offset(littleEndian, big, hasNext ? (ulong)(tableEnd + outOfLine.Count) : 0));
        file.AddRange(outOfLine);
    }

    /// <summary>Encodes the values of an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <returns>The bytes of the values.</returns>
    private static byte[] Encode(TiffTestEntry entry, bool littleEndian)
    {
        var bytes = new List<byte>();
        foreach (var value in entry.Values)
        {
            switch (entry.Type)
            {
                case TiffTestEntry.ByteType:
                    {
                        bytes.Add((byte)value);
                        break;
                    }

                case TiffTestEntry.ShortType:
                    {
                        bytes.AddRange(Short(littleEndian, (ushort)value));
                        break;
                    }

                case TiffTestEntry.Long8Type:
                    {
                        bytes.AddRange(Long8(littleEndian, value));
                        break;
                    }

                default:
                    {
                        bytes.AddRange(Long(littleEndian, (uint)value));
                        break;
                    }
            }
        }

        return [.. bytes];
    }

    /// <summary>Encodes an offset or count as a four or eight byte field.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="big">Whether the field is eight bytes wide.</param>
    /// <param name="value">The value.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Offset(bool littleEndian, bool big, ulong value) => big ? Long8(littleEndian, value) : Long(littleEndian, (uint)value);

    /// <summary>Pads a file to an even length.</summary>
    /// <param name="file">The file so far.</param>
    private static void PadToEven(List<byte> file)
    {
        if ((file.Count & 1) != 0)
        {
            file.Add(0);
        }
    }

    /// <summary>Replaces bytes already written.</summary>
    /// <param name="file">The file so far.</param>
    /// <param name="offset">The first byte to replace.</param>
    /// <param name="bytes">The new bytes.</param>
    private static void Overwrite(List<byte> file, int offset, byte[] bytes)
    {
        for (var index = 0; index < bytes.Length; index++)
        {
            file[offset + index] = bytes[index];
        }
    }

    /// <summary>Encodes a short.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="value">The value.</param>
    /// <returns>The two bytes.</returns>
    private static byte[] Short(bool littleEndian, ushort value)
    {
        var bytes = new byte[sizeof(ushort)];
        if (littleEndian)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        }

        return bytes;
    }

    /// <summary>Encodes a long.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="value">The value.</param>
    /// <returns>The four bytes.</returns>
    private static byte[] Long(bool littleEndian, uint value)
    {
        var bytes = new byte[sizeof(uint)];
        if (littleEndian)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }

        return bytes;
    }

    /// <summary>Encodes a 64-bit integer.</summary>
    /// <param name="littleEndian">Whether to write little-endian fields.</param>
    /// <param name="value">The value.</param>
    /// <returns>The eight bytes.</returns>
    private static byte[] Long8(bool littleEndian, ulong value)
    {
        var bytes = new byte[sizeof(ulong)];
        if (littleEndian)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        }

        return bytes;
    }
}
