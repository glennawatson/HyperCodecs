// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp4;

namespace HyperCodecs.Images.Avif;

/// <summary>Finds and reads the ordered byte extents of one AVIF item.</summary>
internal static class AvifItemLocations
{
    /// <summary>The item location table.</summary>
    private const uint ItemLocation = 0x696C6F63;

    /// <summary>The data box inside file-level metadata.</summary>
    private const uint ItemData = 0x69646174;

    /// <summary>The mask for one four-bit field.</summary>
    private const int NibbleMask = 0x0F;

    /// <summary>The bit shift between packed width fields.</summary>
    private const int NibbleShift = 4;

    /// <summary>The location table version with 32-bit item identifiers.</summary>
    private const int WideIdentifierVersion = 2;

    /// <summary>Locates the primary item's extents without allocating an index.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="itemIdentifier">The target item identifier.</param>
    /// <param name="cancellationToken">Cancels location parsing.</param>
    /// <returns>The extent table for the requested item.</returns>
    /// <exception cref="InvalidDataException">The location table does not describe the requested item.</exception>
    internal static AvifItemLocation Find(ReadOnlySpan<byte> source, Mp4Box metadata, uint itemIdentifier, CancellationToken cancellationToken)
    {
        var box = AvifBoxes.Require(source, metadata, ItemLocation, cancellationToken);
        var reader = ReadTable(source[box.Start..box.End], out var version, out var widths, out var count);
        for (var index = 0U; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = ReadEntry(ref reader, box.End, version, widths);
            if (entry.Identifier != itemIdentifier)
            {
                continue;
            }

            var data = ResolveData(source, metadata, entry.Method, entry.Reference, cancellationToken);
            return new(data, entry.Extents, entry.Count, widths, entry.BaseOffset);
        }

        throw new InvalidDataException("The AVIF item has no location entry.");
    }

    /// <summary>Resolves the grid's tile locations in one walk through the extent table.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="cells">The grid references sorted by item identifier.</param>
    /// <param name="cancellationToken">Cancels extent-table traversal.</param>
    /// <exception cref="InvalidDataException">A tile has invalid or duplicate location data.</exception>
    internal static void ReadGrid(ReadOnlySpan<byte> source, Mp4Box metadata, Span<AvifGridCell> cells, CancellationToken cancellationToken)
    {
        var box = AvifBoxes.Require(source, metadata, ItemLocation, cancellationToken);
        var reader = ReadTable(source[box.Start..box.End], out var version, out var widths, out var count);
        for (var index = 0U; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = ReadEntry(ref reader, box.End, version, widths);
            var match = AvifGridCell.Find(cells, entry.Identifier);
            if (match < 0)
            {
                continue;
            }

            if (entry.Count == 0 || cells[match].Location.ExtentCount != 0)
            {
                throw new InvalidDataException("Invalid or repeated AVIF grid tile location.");
            }

            var data = ResolveData(source, metadata, entry.Method, entry.Reference, cancellationToken);
            cells[match].Location = new(data, entry.Extents, entry.Count, widths, entry.BaseOffset);
        }
    }

    /// <summary>Checks every extent before callers write to an output buffer.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="item">The item location and its extent table.</param>
    /// <param name="cancellationToken">Cancels extent validation.</param>
    /// <returns>The total item length in bytes.</returns>
    /// <exception cref="InvalidDataException">The item extents cannot describe a nonempty buffer.</exception>
    internal static int Measure(ReadOnlySpan<byte> source, in AvifItemLocation item, CancellationToken cancellationToken)
    {
        if (item.ExtentCount == 0)
        {
            throw new InvalidDataException("Invalid AVIF item extent count.");
        }

        var reader = new AvifFields(source[item.Extents]);
        var total = 0;
        for (var index = 0; index < item.ExtentCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var extent = ReadExtent(source, item, ref reader);
            if (extent.Length > int.MaxValue - total)
            {
                throw new InvalidDataException("AVIF item extents exceed the maximum buffer length.");
            }

            total += extent.Length;
        }

        return total != 0 ? total : throw new InvalidDataException("The primary AVIF item has no data.");
    }

    /// <summary>Returns a single extent directly from the source bytes.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="item">The item location with exactly one extent.</param>
    /// <param name="cancellationToken">Cancels extent validation.</param>
    /// <returns>The compressed AV1 item without copying.</returns>
    internal static ReadOnlySpan<byte> ReadSingle(ReadOnlySpan<byte> source, scoped in AvifItemLocation item, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var reader = new AvifFields(source[item.Extents]);
        return ReadExtent(source, item, ref reader);
    }

    /// <summary>Copies validated extents in item order.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="item">The validated item location and extents.</param>
    /// <param name="destination">A buffer large enough for all extents.</param>
    /// <param name="cancellationToken">Cancels extent copying.</param>
    internal static void Copy(ReadOnlySpan<byte> source, in AvifItemLocation item, Span<byte> destination, CancellationToken cancellationToken)
    {
        var reader = new AvifFields(source[item.Extents]);
        for (var index = 0; index < item.ExtentCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var extent = ReadExtent(source, item, ref reader);
            extent.CopyTo(destination);
            destination = destination[extent.Length..];
        }
    }

    /// <summary>Decodes the location table header and returns the unread entries.</summary>
    /// <param name="payload">The complete location box payload.</param>
    /// <param name="version">Receives the location table version.</param>
    /// <param name="widths">Receives the packed widths of the extent fields.</param>
    /// <param name="count">Receives the number of entries.</param>
    /// <returns>The reader positioned at the first entry.</returns>
    /// <exception cref="InvalidDataException">The location table version is invalid.</exception>
    private static AvifFields ReadTable(ReadOnlySpan<byte> payload, out byte version, out AvifLocationWidths widths, out uint count)
    {
        var reader = new AvifFields(payload);
        version = reader.ReadVersion();
        if (version > WideIdentifierVersion)
        {
            throw new InvalidDataException("Invalid AVIF item location version.");
        }

        widths = ReadWidths(ref reader, version);
        count = version < WideIdentifierVersion ? reader.UInt16() : reader.UInt32();
        return reader;
    }

    /// <summary>Reads one item location and bounds its extent descriptors within the table.</summary>
    /// <param name="reader">The remaining location fields.</param>
    /// <param name="end">The table's end offset in the file.</param>
    /// <param name="version">The table version.</param>
    /// <param name="widths">The extent field widths.</param>
    /// <returns>The parsed location entry.</returns>
    private static LocationEntry ReadEntry(ref AvifFields reader, int end, byte version, AvifLocationWidths widths)
    {
        var identifier = version < WideIdentifierVersion ? reader.UInt16() : reader.UInt32();
        var method = version == 0 ? 0 : reader.UInt16() & NibbleMask;
        var reference = reader.UInt16();
        var baseOffset = reader.ReadVariable(widths.BaseOffset);
        var count = reader.UInt16();
        var start = end - reader.Length;
        _ = reader.Take(count * (widths.Index + widths.Offset + widths.Length));
        return new(identifier, method, reference, baseOffset, count, start..(end - reader.Length));
    }

    /// <summary>Reads the four packed byte widths in an item location table.</summary>
    /// <param name="reader">The item location table fields.</param>
    /// <param name="version">The item location box version.</param>
    /// <returns>The unpacked field widths.</returns>
    /// <exception cref="InvalidDataException">An item location field has an invalid width.</exception>
    private static AvifLocationWidths ReadWidths(ref AvifFields reader, byte version)
    {
        var first = reader.Byte();
        var second = reader.Byte();
        var widths = new AvifLocationWidths(first >> NibbleShift, first & NibbleMask, second >> NibbleShift, second & NibbleMask);
        if (!ValidWidth(widths.Offset) || !ValidWidth(widths.Length) || !ValidWidth(widths.BaseOffset) || !ValidWidth(widths.Index)
            || (version == 0 && widths.Index != 0))
        {
            throw new InvalidDataException("Invalid AVIF item location field widths.");
        }

        return widths;
    }

    /// <summary>Tests the widths allowed for a variable-size item location field.</summary>
    /// <param name="width">A field width in bytes.</param>
    /// <returns>True for an omitted field or a 32-bit or 64-bit integer.</returns>
    private static bool ValidWidth(int width) => width is 0 or sizeof(uint) or sizeof(ulong);

    /// <summary>Resolves the region to which the extent offsets are relative.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="metadata">The file-level metadata content.</param>
    /// <param name="method">The item construction method.</param>
    /// <param name="reference">The data reference index.</param>
    /// <param name="cancellationToken">Cancels box traversal.</param>
    /// <returns>The file region containing the item's extents.</returns>
    /// <exception cref="NotSupportedException">The item has an external or item-to-item reference.</exception>
    private static Mp4Box ResolveData(ReadOnlySpan<byte> source, Mp4Box metadata, int method, ushort reference, CancellationToken cancellationToken)
    {
        if (reference != 0)
        {
            throw new NotSupportedException("External AVIF item data references are not supported.");
        }

        return method switch
        {
            0 => new(0, 0, source.Length),
            1 => AvifBoxes.Require(source, metadata, ItemData, cancellationToken),
            _ => throw new NotSupportedException("The AVIF item does not use file or item-data box offsets."),
        };
    }

    /// <summary>Returns a single extent after validating its absolute offset and length.</summary>
    /// <param name="source">The file bytes.</param>
    /// <param name="item">The item location and extent table.</param>
    /// <param name="reader">The remaining extent descriptors.</param>
    /// <returns>A slice of the file bytes matching this extent.</returns>
    /// <exception cref="InvalidDataException">The extent points outside its data region.</exception>
    private static ReadOnlySpan<byte> ReadExtent(ReadOnlySpan<byte> source, scoped in AvifItemLocation item, scoped ref AvifFields reader)
    {
        _ = reader.ReadVariable(item.Widths.Index);
        var relativeOffset = reader.ReadVariable(item.Widths.Offset);
        var length = reader.ReadVariable(item.Widths.Length);
        var dataLength = (ulong)(item.Data.End - item.Data.Start);
        if (item.BaseOffset > dataLength || relativeOffset > dataLength - item.BaseOffset)
        {
            throw new InvalidDataException("An AVIF item extent starts outside its data source.");
        }

        var offset = item.BaseOffset + relativeOffset;
        var remaining = dataLength - offset;
        if (length == 0)
        {
            length = ImplicitLength(item.ExtentCount, dataLength);
        }

        if (length > remaining)
        {
            throw new InvalidDataException("An AVIF item extent ends outside its data source.");
        }

        return source.Slice(item.Data.Start + (int)offset, (int)length);
    }

    /// <summary>Resolves an omitted or zero length to the entire data source for one extent.</summary>
    /// <param name="count">The number of extents in the item.</param>
    /// <param name="dataLength">The full length of the data source.</param>
    /// <returns>The full source length.</returns>
    /// <exception cref="InvalidDataException">The item has several extents and requires explicit lengths.</exception>
    private static ulong ImplicitLength(int count, ulong dataLength) => count == 1
        ? dataLength
        : throw new InvalidDataException("AVIF items with multiple extents need explicit extent lengths.");

    /// <summary>The stored location and extent metadata of one item.</summary>
    /// <param name="Identifier">The item identifier.</param>
    /// <param name="Method">The offset construction method.</param>
    /// <param name="Reference">The optional external data reference index.</param>
    /// <param name="BaseOffset">The offset added to all extents.</param>
    /// <param name="Count">The extent count.</param>
    /// <param name="Extents">The range of the extent descriptors in the file.</param>
    private readonly record struct LocationEntry(uint Identifier, int Method, ushort Reference, ulong BaseOffset, ushort Count, Range Extents);
}
