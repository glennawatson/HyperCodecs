// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Icc;

/// <summary>Appends aligned ICC elements and their unpadded ranges to a caller-owned profile buffer.</summary>
internal ref struct IccProfileTagWriter
{
    /// <summary>The signature and reserved word that prefix every element.</summary>
    internal const int ElementHeaderBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The low bits cleared to align element offsets to four bytes.</summary>
    private const long AlignmentMask = 3;

    /// <summary>The reserved profile output.</summary>
    private readonly Span<byte> _profile;

    /// <summary>The first byte of the next table entry.</summary>
    private int _entryOffset;

    /// <summary>The first byte of the next element beyond the directory.</summary>
    private int _elementOffset;

    /// <summary>Initializes a new instance of the <see cref="IccProfileTagWriter"/> struct.</summary>
    /// <param name="profile">The pre-sized output buffer.</param>
    /// <param name="count">The number of directory entries.</param>
    internal IccProfileTagWriter(Span<byte> profile, int count)
    {
        _profile = profile;
        _entryOffset = IccTagTable.EntriesOffset;
        _elementOffset = _entryOffset + (IccTagTable.EntryBytes * count);
        BinaryPrimitives.WriteUInt32BigEndian(profile[IccTagTable.CountOffset..], (uint)count);
    }

    /// <summary>Rounds an element length up to its padded length.</summary>
    /// <param name="length">The raw element length.</param>
    /// <returns>The four-byte-aligned length.</returns>
    internal static long Align(long length) => (length + AlignmentMask) & ~AlignmentMask;

    /// <summary>Appends the directory entry and reserves an element payload after its type header.</summary>
    /// <param name="signature">The four tag signature bytes.</param>
    /// <param name="type">The four element type signature bytes.</param>
    /// <param name="payloadLength">The number of bytes following the common type header, excluding any padding.</param>
    /// <returns>Only the payload bytes the caller must write.</returns>
    internal Span<byte> Append(scoped ReadOnlySpan<byte> signature, scoped ReadOnlySpan<byte> type, int payloadLength)
    {
        var length = ElementHeaderBytes + payloadLength;
        var paddedLength = (int)Align(length);
        var entry = _profile.Slice(_entryOffset, IccTagTable.EntryBytes);
        var element = _profile.Slice(_elementOffset, paddedLength);
        signature.CopyTo(entry);
        BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(uint)..], (uint)_elementOffset);
        BinaryPrimitives.WriteUInt32BigEndian(entry[(sizeof(uint) + sizeof(uint))..], (uint)length);
        type.CopyTo(element);
        element[sizeof(uint)..ElementHeaderBytes].Clear();
        element[length..].Clear();
        _entryOffset += IccTagTable.EntryBytes;
        _elementOffset += paddedLength;
        return element[ElementHeaderBytes..length];
    }
}
