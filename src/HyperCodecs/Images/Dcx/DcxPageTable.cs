// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Pcx;

namespace HyperCodecs.Images.Dcx;

/// <summary>Validates the DCX page directory and bounds each embedded PCX page.</summary>
internal static class DcxPageTable
{
    /// <summary>The little-endian DCX signature.</summary>
    internal const uint Signature = 0x3ADE68B1;

    /// <summary>The maximum number of offset words, including any terminator.</summary>
    internal const int MaximumEntries = 1024;

    /// <summary>The header size with all offset words present.</summary>
    internal const int MaximumHeaderBytes = sizeof(uint) + (MaximumEntries * sizeof(uint));

    /// <summary>The smallest directory end, after the magic, one offset and a terminator.</summary>
    private const int MinimumHeaderBytes = 12;

    /// <summary>Checks the signature without interpreting the directory.</summary>
    /// <param name="source">The encoded data.</param>
    /// <returns>Whether the source starts with the DCX signature.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32LittleEndian(source) == Signature;

    /// <summary>Returns the bytes occupied by validated, nonzero page offsets.</summary>
    /// <param name="source">The complete DCX file.</param>
    /// <param name="cancellationToken">Cancels directory traversal.</param>
    /// <returns>The directory entries, excluding the terminator and padding.</returns>
    /// <exception cref="InvalidDataException">The DCX header or page directory is invalid.</exception>
    internal static ReadOnlySpan<byte> Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < MinimumHeaderBytes + PcxHeader.Length || !Matches(source))
        {
            throw new InvalidDataException("Invalid DCX header.");
        }

        var firstPage = BinaryPrimitives.ReadUInt32LittleEndian(source[sizeof(uint)..]);
        var lastPageStart = (uint)(source.Length - PcxHeader.Length);
        if (firstPage < MinimumHeaderBytes || firstPage > lastPageStart)
        {
            throw new InvalidDataException("The first DCX page lies outside the page area.");
        }

        // Some writers omit unused words. The first page always bounds the directory.
        var directoryEnd = Math.Min((int)firstPage, MaximumHeaderBytes);
        return ReadEntries(source[sizeof(uint)..directoryEnd], lastPageStart, cancellationToken);
    }

    /// <summary>Finds the byte range of a zero-based page in a validated directory.</summary>
    /// <param name="entries">The validated offset words without the terminator.</param>
    /// <param name="sourceLength">The complete file length.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <returns>The page range within the source.</returns>
    internal static Range GetPage(ReadOnlySpan<byte> entries, int sourceLength, int pageIndex)
    {
        var pageCount = entries.Length / sizeof(uint);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, pageCount);

        var start = (int)BinaryPrimitives.ReadUInt32LittleEndian(entries[(pageIndex * sizeof(uint))..]);
        var nextPage = pageIndex + 1;
        var end = nextPage < pageCount
            ? (int)BinaryPrimitives.ReadUInt32LittleEndian(entries[(nextPage * sizeof(uint))..])
            : sourceLength;
        return start..end;
    }

    /// <summary>Checks that offsets are ordered, non-overlapping and begin outside the directory.</summary>
    /// <param name="entries">The bytes before the first page, capped at the largest directory size.</param>
    /// <param name="lastPageStart">The last byte offset at which a complete PCX header can start.</param>
    /// <param name="cancellationToken">Cancels directory traversal.</param>
    /// <returns>The validated nonzero entries.</returns>
    /// <exception cref="InvalidDataException">Page offsets overlap or exceed the file bounds, or a shortened directory lacks its terminator.</exception>
    private static ReadOnlySpan<byte> ReadEntries(ReadOnlySpan<byte> entries, uint lastPageStart, CancellationToken cancellationToken)
    {
        uint minimumOffset = 0;
        for (var position = 0; position <= entries.Length - sizeof(uint); position += sizeof(uint))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(entries[position..]);
            if (offset == 0)
            {
                return entries[..position];
            }

            if (offset < minimumOffset || offset > lastPageStart)
            {
                throw new InvalidDataException("DCX page offsets overlap or lie outside the file.");
            }

            minimumOffset = offset + PcxHeader.Length;
        }

        // A directory using all 1024 words has no room for a terminator.
        return entries.Length == MaximumEntries * sizeof(uint)
            ? entries
            : throw new InvalidDataException("The DCX page directory is missing its terminator.");
    }
}
