// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Validates and assembles local JPX fragments (T.801 M.11.3.1).</summary>
internal static class Jpeg2000Fragments
{
    /// <summary>Gets the type of the only child of a fragment table.</summary>
    private const uint ListType = 0x666C7374;

    /// <summary>Gets the position of the data reference within each entry.</summary>
    private const int ReferenceOffset = sizeof(ulong) + sizeof(uint);

    /// <summary>Gets the size of one offset, length and data reference entry.</summary>
    private const int EntrySize = ReferenceOffset + sizeof(ushort);

    /// <summary>Returns a borrowed slice when the validated entries occupy one contiguous range in list order.</summary>
    /// <param name="source">The whole JPX file. Entry offsets are relative to its first byte.</param>
    /// <param name="table">The single Fragment List box, with its header.</param>
    /// <param name="token">Cancels fragment validation.</param>
    /// <param name="scattered">The validated list when the codestream needs assembly.</param>
    /// <returns>The codestream when it does not require copying.</returns>
    internal static ReadOnlySpan<byte> Read(ReadOnlySpan<byte> source, ReadOnlySpan<byte> table, CancellationToken token, out Jpeg2000FragmentList scattered)
    {
        var entries = ReadEntries(table);
        var description = Measure(source.Length, entries, token);
        scattered = description.Offset < 0 ? new(entries, description.Length) : default;
        return description.Offset < 0 ? default : source.Slice(description.Offset, description.Length);
    }

    /// <summary>Reads SIZ without assembling the remaining codestream.</summary>
    /// <param name="source">The complete JPX file.</param>
    /// <param name="list">The validated local fragments in codestream order.</param>
    /// <param name="token">Cancels reading the size marker.</param>
    /// <returns>The validated image layout.</returns>
    /// <exception cref="InvalidDataException">The fragments do not contain a complete JPEG 2000 size marker.</exception>
    internal static Jpeg2000HeaderLayout ReadImageLayout(ReadOnlySpan<byte> source, Jpeg2000FragmentList list, CancellationToken token)
    {
        const int MarkerBytes = sizeof(uint);
        const int LengthEnd = MarkerBytes + sizeof(ushort);
        const int StackHeaderBytes = 64;
        Span<byte> header = stackalloc byte[Math.Min(list.ByteCount, StackHeaderBytes)];
        CopyBytes(source, list.Entries, header, token);
        if (header.Length < LengthEnd || !header.StartsWith(Jpeg2000Image.CodestreamSignature))
        {
            throw new InvalidDataException("The JPX fragments do not start with complete JPEG 2000 size markers.");
        }

        var headerLength = MarkerBytes + BinaryPrimitives.ReadUInt16BigEndian(header[MarkerBytes..]);
        if (headerLength > list.ByteCount)
        {
            throw new InvalidDataException("The JPX fragments end before the JPEG 2000 size marker is complete.");
        }

        return headerLength <= header.Length
            ? Jpeg2000Header.ReadSize(header)
            : ReadLargeImageLayout(source, list, headerLength, token);
    }

    /// <summary>Copies a validated list in codestream order without touching the unused destination tail.</summary>
    /// <param name="source">The same JPX file used when validating the entries.</param>
    /// <param name="list">The validated local fragment list.</param>
    /// <param name="destination">The caller's separate assembly buffer.</param>
    /// <param name="token">Cancels fragment assembly.</param>
    /// <returns>The assembled codestream in the caller's buffer.</returns>
    /// <exception cref="ArgumentException">The used destination overlaps the encoded file.</exception>
    internal static ReadOnlySpan<byte> Copy(scoped ReadOnlySpan<byte> source, scoped Jpeg2000FragmentList list, Span<byte> destination, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, list.ByteCount, nameof(destination));
        var result = destination[..list.ByteCount];
        if (source.Overlaps(result))
        {
            throw new ArgumentException("The JPX codestream buffer overlaps the encoded file.", nameof(destination));
        }

        CopyBytes(source, list.Entries, result, token);
        return result;
    }

    /// <summary>Assembles only SIZ when its component records do not fit on the stack.</summary>
    /// <param name="source">The complete JPX file.</param>
    /// <param name="list">The validated local fragments in codestream order.</param>
    /// <param name="headerLength">The byte length through the final component record.</param>
    /// <param name="token">Cancels reading the size marker.</param>
    /// <returns>The validated image layout.</returns>
    private static Jpeg2000HeaderLayout ReadLargeImageLayout(ReadOnlySpan<byte> source, Jpeg2000FragmentList list, int headerLength, CancellationToken token)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(headerLength);
        try
        {
            var header = buffer.AsSpan(0, headerLength);
            CopyBytes(source, list.Entries, header, token);
            return Jpeg2000Header.ReadSize(header);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Copies as much data as the destination needs from the validated fragments.</summary>
    /// <param name="source">The complete JPX file.</param>
    /// <param name="entries">The validated local fragment records.</param>
    /// <param name="destination">The desired prefix or entire codestream.</param>
    /// <param name="token">Cancels copying.</param>
    private static void CopyBytes(ReadOnlySpan<byte> source, ReadOnlySpan<byte> entries, Span<byte> destination, CancellationToken token)
    {
        for (; !destination.IsEmpty; entries = entries[EntrySize..])
        {
            token.ThrowIfCancellationRequested();
            var offset = (int)BinaryPrimitives.ReadUInt64BigEndian(entries);
            var length = Math.Min((int)BinaryPrimitives.ReadUInt32BigEndian(entries[sizeof(ulong)..]), destination.Length);
            source.Slice(offset, length).CopyTo(destination);
            destination = destination[length..];
        }
    }

    /// <summary>Reads the sole FLST child and checks that NF describes its exact number of entries.</summary>
    /// <param name="table">The single Fragment List box, with its header.</param>
    /// <returns>The table without its header and count.</returns>
    /// <exception cref="InvalidDataException">The fragment list or count is invalid.</exception>
    private static ReadOnlySpan<byte> ReadEntries(ReadOnlySpan<byte> table)
    {
        var list = Jp2Boxes.ReadBox(ref table, out var type);
        if (type != ListType || !table.IsEmpty || list.Length < sizeof(ushort))
        {
            throw new InvalidDataException("The JPX fragment table must contain exactly one fragment list.");
        }

        var count = BinaryPrimitives.ReadUInt16BigEndian(list);
        var entries = list[sizeof(ushort)..];
        return count != 0 && entries.Length == count * EntrySize
            ? entries
            : throw new InvalidDataException("Invalid JPX codestream fragment count.");
    }

    /// <summary>Checks ranges and finds their total length and the start of a contiguous run, if any.</summary>
    /// <param name="fileLength">The size of the file containing the fragments.</param>
    /// <param name="entries">The complete entries in codestream order.</param>
    /// <param name="token">Cancels fragment validation.</param>
    /// <returns>The starting offset, or minus one for scattered data, and the total length.</returns>
    /// <exception cref="InvalidDataException">The codestream is empty.</exception>
    private static Range Measure(int fileLength, ReadOnlySpan<byte> entries, CancellationToken token)
    {
        var start = 0;
        var count = 0;
        for (; !entries.IsEmpty; entries = entries[EntrySize..])
        {
            token.ThrowIfCancellationRequested();
            var fragment = ReadRange(fileLength, entries, count);
            if (fragment.Length == 0)
            {
                continue;
            }

            start = count == 0 ? fragment.Offset : Extend(start, count, fragment.Offset);
            count += fragment.Length;
        }

        return count == 0 ? throw new InvalidDataException("The JPX fragmented codestream is empty.") : new(start, count);
    }

    /// <summary>Rejects the entry unless its data is local, bounded and representable in a single span.</summary>
    /// <param name="fileLength">The size of the current file.</param>
    /// <param name="entry">The current entry followed by the remaining entries.</param>
    /// <param name="used">The length of the preceding fragments.</param>
    /// <returns>The validated range within the file.</returns>
    /// <exception cref="NotSupportedException">The entry refers to a different resource.</exception>
    /// <exception cref="InvalidDataException">The range or assembled length is outside the supported bounds.</exception>
    private static Range ReadRange(int fileLength, ReadOnlySpan<byte> entry, int used)
    {
        if (BinaryPrimitives.ReadUInt16BigEndian(entry[ReferenceOffset..]) != 0)
        {
            throw new NotSupportedException("External JPX codestream fragments are not supported.");
        }

        var offset = BinaryPrimitives.ReadUInt64BigEndian(entry);
        var length = BinaryPrimitives.ReadUInt32BigEndian(entry[sizeof(ulong)..]);
        if (offset > (ulong)fileLength || length > (ulong)fileLength - offset || length > int.MaxValue - used)
        {
            throw new InvalidDataException("A JPX codestream fragment is outside the file or the assembled codestream is too large.");
        }

        return new((int)offset, (int)length);
    }

    /// <summary>Retains the start only if the next entry immediately follows the preceding data.</summary>
    /// <param name="start">The beginning of the contiguous run, or minus one for scattered data.</param>
    /// <param name="count">The byte length already inspected.</param>
    /// <param name="next">The offset of the current fragment.</param>
    /// <returns>The original start or minus one.</returns>
    private static int Extend(int start, int count, int next) => start >= 0 && start + count == next ? start : -1;

    /// <summary>A checked byte range within the file or whole codestream length.</summary>
    /// <param name="Offset">The zero-based start offset, or minus one for scattered data.</param>
    /// <param name="Length">The byte length.</param>
    private readonly record struct Range(int Offset, int Length);
}
