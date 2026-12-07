// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds original T.801 fragment-table test inputs.</summary>
internal static class JpxFragmentInput
{
    /// <summary>Gets the length of an offset, length and data-reference record.</summary>
    internal const int EntrySize = sizeof(ulong) + sizeof(uint) + sizeof(ushort);

    /// <summary>Writes ordered offsets into either one media box or media boxes in reverse file order.</summary>
    /// <param name="raw">The encoded codestream.</param>
    /// <param name="split">Where to split the codestream, or its length for one fragment.</param>
    /// <param name="reverse">Whether to write the second part first, in a separate media box.</param>
    /// <returns>The JPX stream.</returns>
    internal static byte[] Wrap(ReadOnlySpan<byte> raw, int split, bool reverse) => Wrap(raw, split, reverse, []);

    /// <summary>Writes local codestream fragments with optional presentation defaults.</summary>
    /// <param name="raw">The encoded codestream.</param>
    /// <param name="split">Where to split the codestream, or its length for one fragment.</param>
    /// <param name="reverse">Whether to write the second part first, in a separate media box.</param>
    /// <param name="defaults">The optional JP2H payload containing the presentation defaults.</param>
    /// <returns>The JPX stream.</returns>
    internal static byte[] Wrap(ReadOnlySpan<byte> raw, int split, bool reverse, ReadOnlySpan<byte> defaults)
    {
        var output = new ArrayBufferWriter<byte>();
        output.Write(Jpeg2000Image.Jp2Signature);
        Jp2OpacityInput.WriteBox(output, "ftyp"u8, [.. "jpx "u8, 0, 0, 0, 0, .. "jpx "u8]);
        Jp2OpacityInput.WriteBox(output, "rreq"u8, [1, 0, 0, 0, 0, 0, 0]);
        if (!defaults.IsEmpty)
        {
            Jp2OpacityInput.WriteBox(output, "jp2h"u8, defaults);
        }

        var firstOffset = WriteMedia(output, raw, split, reverse, out var secondOffset);
        Span<byte> list = stackalloc byte[sizeof(ushort) + EntrySize + EntrySize];
        list.Clear();
        var count = 1;
        WriteEntry(list[sizeof(ushort)..], firstOffset, split);
        if (split < raw.Length)
        {
            count++;
            WriteEntry(list[(sizeof(ushort) + EntrySize)..], secondOffset, raw.Length - split);
        }

        BinaryPrimitives.WriteUInt16BigEndian(list, (ushort)count);
        var table = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(table, "flst"u8, list[..(sizeof(ushort) + (count * EntrySize))]);
        Jp2OpacityInput.WriteBox(output, "ftbl"u8, table.WrittenSpan);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Appends the media bytes after the JPX headers.</summary>
    /// <param name="output">The accumulating JPX file.</param>
    /// <param name="raw">The encoded codestream.</param>
    /// <param name="split">The byte offset of the second fragment.</param>
    /// <param name="reverse">Whether to split media into two boxes in reverse order.</param>
    /// <param name="secondOffset">The file position of the second fragment.</param>
    /// <returns>The file position of the first fragment.</returns>
    private static int WriteMedia(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> raw, int split, bool reverse, out int secondOffset)
    {
        var start = output.WrittenCount + Jp2Boxes.HeaderSize;
        if (reverse)
        {
            secondOffset = start;
            Jp2OpacityInput.WriteBox(output, "mdat"u8, raw[split..]);
            start = output.WrittenCount + Jp2Boxes.HeaderSize;
            Jp2OpacityInput.WriteBox(output, "mdat"u8, raw[..split]);
        }
        else
        {
            secondOffset = start + split;
            Jp2OpacityInput.WriteBox(output, "mdat"u8, raw);
        }

        return start;
    }

    /// <summary>Writes one local fragment record into a zeroed range.</summary>
    /// <param name="entry">The record storage.</param>
    /// <param name="offset">The absolute file offset.</param>
    /// <param name="length">The length in bytes.</param>
    private static void WriteEntry(Span<byte> entry, int offset, int length)
    {
        BinaryPrimitives.WriteUInt64BigEndian(entry, (ulong)offset);
        BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(ulong)..], (uint)length);
    }
}
