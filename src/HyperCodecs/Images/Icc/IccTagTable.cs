// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Icc;

/// <summary>Checks and reads the directory shared by ICC v2 and v4 profiles.</summary>
internal static class IccTagTable
{
    /// <summary>The first directory entry follows the tag count.</summary>
    internal const int EntriesOffset = CountOffset + sizeof(uint);

    /// <summary>The tag count immediately follows the fixed header.</summary>
    internal const int CountOffset = 128;

    /// <summary>The size of one signature, offset, and length entry.</summary>
    internal const int EntryBytes = 12;

    /// <summary>The type signature and reserved word at the front of each tag element.</summary>
    private const int TagHeaderBytes = 8;

    /// <summary>The offset of the length within a directory entry.</summary>
    private const int LengthOffset = 8;

    /// <summary>Tag elements are aligned to four bytes.</summary>
    private const uint Alignment = 4;

    /// <summary>The largest directory checked without renting a buffer.</summary>
    private const int StackEntries = 32;

    /// <summary>Validates table bounds, unique signatures, and tag element ranges.</summary>
    /// <param name="profile">The declared profile bytes.</param>
    /// <param name="allowLegacyDescriptions">Whether unused ICC v2 description storage may contain other elements.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>The validated tag count.</returns>
    /// <exception cref="InvalidDataException">The tag directory is truncated or its entries are invalid.</exception>
    internal static int Validate(ReadOnlySpan<byte> profile, bool allowLegacyDescriptions, CancellationToken cancellationToken)
    {
        var count = BinaryPrimitives.ReadUInt32BigEndian(profile[CountOffset..]);
        if (count > (profile.Length - EntriesOffset) / EntryBytes)
        {
            throw new InvalidDataException("The ICC tag directory extends past the declared profile size.");
        }

        var length = (int)count;
        var rented = length > StackEntries ? ArrayPool<IccTagEntry>.Shared.Rent(length) : null;
        try
        {
            Span<IccTagEntry> tags = rented is null ? stackalloc IccTagEntry[length] : rented.AsSpan(0, length);
            ReadEntries(profile, tags, cancellationToken);
            ValidateSignatures(tags, cancellationToken);
            ValidateRanges(profile, tags, allowLegacyDescriptions, cancellationToken);
            return length;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<IccTagEntry>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Reads a directory entry by its validated index.</summary>
    /// <param name="profile">The declared profile bytes.</param>
    /// <param name="index">The zero-based directory index.</param>
    /// <returns>The tag location and signature.</returns>
    internal static IccTagEntry ReadEntry(ReadOnlySpan<byte> profile, int index)
    {
        var entry = profile[(EntriesOffset + (index * EntryBytes))..];
        return new(
            BinaryPrimitives.ReadUInt32BigEndian(entry),
            BinaryPrimitives.ReadUInt32BigEndian(entry[sizeof(uint)..]),
            BinaryPrimitives.ReadUInt32BigEndian(entry[LengthOffset..]));
    }

    /// <summary>Checks that an element is aligned and resides entirely beyond the directory.</summary>
    /// <param name="tag">The directory entry.</param>
    /// <param name="profileLength">The declared profile length.</param>
    /// <param name="tagCount">The validated tag count.</param>
    /// <exception cref="InvalidDataException">The tag element is misaligned or out of bounds.</exception>
    internal static void ValidateRange(IccTagEntry tag, int profileLength, int tagCount)
    {
        if (tag.Offset < EntriesOffset + (tagCount * EntryBytes)
            || tag.Offset % Alignment != 0
            || tag.Length < TagHeaderBytes
            || (ulong)tag.Offset + tag.Length > (ulong)profileLength)
        {
            throw new InvalidDataException("An ICC tag element has an invalid offset or length.");
        }
    }

    /// <summary>Reads the validated directory into scratch space for uniqueness and overlap checks.</summary>
    /// <param name="profile">The declared profile bytes.</param>
    /// <param name="tags">Scratch space for one entry per tag.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    private static void ReadEntries(ReadOnlySpan<byte> profile, Span<IccTagEntry> tags, CancellationToken cancellationToken)
    {
        for (var index = 0; index < tags.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var tag = ReadEntry(profile, index);
            ValidateRange(tag, profile.Length, tags.Length);
            tags[index] = tag;
        }
    }

    /// <summary>Rejects repeated tag signatures even when their data is shared.</summary>
    /// <param name="tags">The directory entries to sort in place.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <exception cref="InvalidDataException">Two entries have the same signature.</exception>
    private static void ValidateSignatures(Span<IccTagEntry> tags, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        tags.Sort(static (left, right) => left.Signature.CompareTo(right.Signature));
        for (var index = 1; index < tags.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (tags[index - 1].Signature == tags[index].Signature)
            {
                throw new InvalidDataException("The ICC profile contains duplicate tag signatures.");
            }
        }
    }

    /// <summary>Rejects overlapping element data except for whole-element reuse and inactive ICC v2 ScriptCode storage.</summary>
    /// <param name="profile">The declared profile bytes.</param>
    /// <param name="tags">The directory entries to sort in place.</param>
    /// <param name="allowLegacyDescriptions">Whether unused ICC v2 description storage may contain other elements.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <exception cref="InvalidDataException">Two entries overlap outside unused ScriptCode storage without sharing the entire element.</exception>
    private static void ValidateRanges(ReadOnlySpan<byte> profile, Span<IccTagEntry> tags, bool allowLegacyDescriptions, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        tags.Sort(static (left, right) => left.Offset.CompareTo(right.Offset));
        for (var index = 1; index < tags.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var previous = tags[index - 1];
            var current = tags[index];
            if (current.Offset < previous.Offset + previous.Length
                && (current.Offset != previous.Offset || current.Length != previous.Length)
                && (!allowLegacyDescriptions || !IccLegacyDescription.CanShareUnusedScriptCode(
                    profile.Slice((int)previous.Offset, (int)previous.Length),
                    current.Offset - previous.Offset)))
            {
                throw new InvalidDataException("ICC tag elements overlap without sharing the entire element.");
            }
        }
    }
}
