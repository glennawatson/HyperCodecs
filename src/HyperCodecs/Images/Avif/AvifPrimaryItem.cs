// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp4;

namespace HyperCodecs.Images.Avif;

/// <summary>Finds the primary AVIF item and classifies it before bitstream extraction.</summary>
internal static class AvifPrimaryItem
{
    /// <summary>The AV1 coded image item type.</summary>
    internal const uint Av1 = 0x61763031;

    /// <summary>The HEIF grid derived item type.</summary>
    internal const uint Grid = 0x67726964;

    /// <summary>The container of auxiliary, derived and other item references.</summary>
    internal const uint ItemReference = 0x69726566;

    /// <summary>The item information container.</summary>
    private const uint ItemInformation = 0x69696E66;

    /// <summary>A single item information entry.</summary>
    private const uint ItemInformationEntry = 0x696E6665;

    /// <summary>The first item information entry version with four-character item types.</summary>
    private const byte TypedEntryVersion = 2;

    /// <summary>The item information entry version with 32-bit item identifiers.</summary>
    private const byte WideEntryVersion = 3;

    /// <summary>Returns the file-level metadata box's content.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The region containing the metadata's children.</returns>
    /// <exception cref="InvalidDataException">The file does not declare an AVIF brand.</exception>
    /// <exception cref="NotSupportedException">The file has no item-level metadata.</exception>
    internal static Mp4Box GetMetadata(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!AvifBoxes.Matches(source, cancellationToken))
        {
            throw new InvalidDataException("The file does not declare an AVIF brand.");
        }

        var root = new Mp4Box(0, 0, source.Length);
        var metadata = AvifBoxes.Find(source, root, AvifBoxes.Metadata, cancellationToken);
        return metadata.Type == 0
            ? throw new NotSupportedException("The AVIF file has no item-based image metadata; tracks and minimized image boxes are not supported.")
            : AvifBoxes.UnversionedContent(source, metadata);
    }

    /// <summary>Reads the identifier in the primary item box.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="cancellationToken">Cancels box traversal.</param>
    /// <returns>The primary item identifier.</returns>
    /// <exception cref="InvalidDataException">The identifier or box contents are invalid.</exception>
    internal static uint ReadIdentifier(ReadOnlySpan<byte> source, Mp4Box metadata, CancellationToken cancellationToken)
    {
        var box = AvifBoxes.Require(source, metadata, AvifBoxes.PrimaryItem, cancellationToken);
        var reader = new AvifFields(source[box.Start..box.End]);
        var version = reader.ReadVersion();
        if (version > 1)
        {
            throw new InvalidDataException("Invalid AVIF primary item box version.");
        }

        var itemIdentifier = version == 0 ? reader.UInt16() : reader.UInt32();
        return itemIdentifier != 0 && reader.Length == 0 ? itemIdentifier : throw new InvalidDataException("Invalid AVIF primary item identifier.");
    }

    /// <summary>Rejects derived images and protected primary bitstreams that cannot be extracted directly.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="itemIdentifier">The coded item identifier to check.</param>
    /// <param name="cancellationToken">Cancels entry traversal.</param>
    /// <exception cref="InvalidDataException">The information table does not describe the primary item.</exception>
    /// <exception cref="NotSupportedException">The primary item is protected or has a different type.</exception>
    internal static void RequireAv1(ReadOnlySpan<byte> source, Mp4Box metadata, uint itemIdentifier, CancellationToken cancellationToken)
    {
        if (ReadType(source, metadata, itemIdentifier, cancellationToken) != Av1)
        {
            throw new NotSupportedException("The AVIF primary item is not an unprotected AV1 coded image.");
        }
    }

    /// <summary>Gets the item type from its information entry and rejects protected images.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="itemIdentifier">The requested item identifier.</param>
    /// <param name="cancellationToken">Cancels traversal.</param>
    /// <returns>The item's four-character type code.</returns>
    /// <exception cref="InvalidDataException">The item is missing from the table.</exception>
    internal static uint ReadType(ReadOnlySpan<byte> source, Mp4Box metadata, uint itemIdentifier, CancellationToken cancellationToken)
    {
        var box = ReadTable(source, metadata, out var position, out var count, cancellationToken);
        for (var index = 0U; index < count; index++)
        {
            var entry = ReadEntry(source, ref position, box.End, cancellationToken);
            if (entry.Identifier != itemIdentifier)
            {
                continue;
            }

            RequireUnprotected(entry);
            return entry.ItemType;
        }

        throw new InvalidDataException("AVIF primary item has no matching item information entry.");
    }

    /// <summary>Validates the coded items referenced by a grid in one information table scan.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="cells">The references sorted by item identifier.</param>
    /// <param name="cancellationToken">Cancels traversal.</param>
    /// <exception cref="NotSupportedException">A grid tile is not an unprotected coded AV1 item.</exception>
    internal static void ReadGridTypes(ReadOnlySpan<byte> source, Mp4Box metadata, Span<AvifGridCell> cells, CancellationToken cancellationToken)
    {
        var box = ReadTable(source, metadata, out var position, out var count, cancellationToken);
        for (var index = 0U; index < count; index++)
        {
            var entry = ReadEntry(source, ref position, box.End, cancellationToken);
            var match = AvifGridCell.Find(cells, entry.Identifier);
            if (match < 0)
            {
                continue;
            }

            RequireUnprotected(entry);
            if (entry.ItemType != Av1 || cells[match].Coded)
            {
                throw new NotSupportedException("An AVIF grid tile is not a uniquely described AV1 coded image.");
            }

            cells[match].Coded = true;
        }
    }

    /// <summary>Rejects an item graph that might require alpha or other auxiliary content.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="cancellationToken">Cancels box traversal.</param>
    /// <exception cref="NotSupportedException">The AVIF contains item references.</exception>
    internal static void RequireNoReferences(ReadOnlySpan<byte> source, Mp4Box metadata, CancellationToken cancellationToken)
    {
        if (AvifBoxes.Find(source, metadata, ItemReference, cancellationToken).Type != 0)
        {
            throw new NotSupportedException("AVIF decoding does not support files with auxiliary or other item references.");
        }
    }

    /// <summary>Opens the file's item information table.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="position">Receives the first information entry offset.</param>
    /// <param name="count">Receives the number of entries.</param>
    /// <param name="cancellationToken">Cancels traversal.</param>
    /// <returns>The validated table box.</returns>
    /// <exception cref="InvalidDataException">The table uses an invalid version.</exception>
    private static Mp4Box ReadTable(ReadOnlySpan<byte> source, Mp4Box metadata, out int position, out uint count, CancellationToken cancellationToken)
    {
        var box = AvifBoxes.Require(source, metadata, ItemInformation, cancellationToken);
        var reader = new AvifFields(source[box.Start..box.End]);
        var version = reader.ReadVersion();
        if (version > 1)
        {
            throw new InvalidDataException("Invalid AVIF item information box version.");
        }

        count = version == 0 ? reader.UInt16() : reader.UInt32();
        position = box.End - reader.Length;
        return box;
    }

    /// <summary>Reads one typed item information entry.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="position">The next child box position.</param>
    /// <param name="end">The table's end offset.</param>
    /// <param name="cancellationToken">Cancels traversal.</param>
    /// <returns>The typed item or a default value for an unrelated entry.</returns>
    private static ItemEntry ReadEntry(ReadOnlySpan<byte> source, ref int position, int end, CancellationToken cancellationToken)
    {
        var box = AvifBoxes.Next(source, ref position, end, cancellationToken);
        if (box.Type != ItemInformationEntry)
        {
            return default;
        }

        var reader = new AvifFields(source[box.Start..box.End]);
        var version = reader.Byte();
        _ = reader.Take(Mp4Boxes.FullBoxSize - sizeof(byte));
        if (version is not (TypedEntryVersion or WideEntryVersion))
        {
            return default;
        }

        var entryIdentifier = version == TypedEntryVersion ? reader.UInt16() : reader.UInt32();
        var protection = reader.UInt16();
        return new(entryIdentifier, reader.UInt32(), protection);
    }

    /// <summary>Rejects item protection, which this decoder does not unwrap.</summary>
    /// <param name="entry">The item's information entry.</param>
    /// <exception cref="NotSupportedException">The item uses protection.</exception>
    private static void RequireUnprotected(ItemEntry entry)
    {
        if (entry.Protection != 0)
        {
            throw new NotSupportedException("The AVIF coded or derived item is protected.");
        }
    }

    /// <summary>The item class and protection information in a typed entry.</summary>
    /// <param name="Identifier">The item identifier.</param>
    /// <param name="ItemType">The four-character item type.</param>
    /// <param name="Protection">The item protection index.</param>
    private readonly record struct ItemEntry(uint Identifier, uint ItemType, ushort Protection);
}
