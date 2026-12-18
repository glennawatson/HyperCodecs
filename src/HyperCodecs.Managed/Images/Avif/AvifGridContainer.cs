// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Writes an AVIF grid item and its ordered HEIF derived-image references (§4.2.1).</summary>
internal static class AvifGridContainer
{
    /// <summary>Space for grid metadata that does not grow with the number of tiles.</summary>
    internal const int HeaderCapacity = 512;

    /// <summary>The aggregate location, information, reference and association bytes for one tile.</summary>
    internal const int HeaderPerTile = 44;

    /// <summary>The first coded tile identifier, after the derived grid item.</summary>
    private const ushort FirstTile = AvifStillContainer.Item + 1;

    /// <summary>The two four-byte fields in the item extent.</summary>
    private const byte ExtentWidths = 0x44;

    /// <summary>The width of an iloc entry with one extent and a 16-bit item identifier.</summary>
    private const int LocationBytes = (sizeof(ushort) * 3) + (sizeof(uint) * 2);

    /// <summary>Wraps the tile payloads and their raster-order references in one AVIF file.</summary>
    /// <param name="output">Space for the metadata and tile payloads.</param>
    /// <param name="layout">The visible grid dimensions.</param>
    /// <param name="lengths">The lengths of the AV1 items in tile order.</param>
    /// <param name="packets">The consecutive AV1 items.</param>
    /// <param name="cancellationToken">Cancels before publishing the complete item.</param>
    /// <returns>The number of output bytes.</returns>
    internal static int Write(Span<byte> output, AvifGridLayout layout, ReadOnlySpan<int> lengths, ReadOnlySpan<byte> packets, CancellationToken cancellationToken)
    {
        Span<byte> descriptor = stackalloc byte[AvifGridLayout.MaximumPayload];
        var descriptorLength = layout.Write(descriptor);
        var writer = new AvifBoxWriter(output);
        AvifStillContainer.WriteFileType(ref writer);
        var metadata = writer.Begin("meta"u8);
        writer.UInt32(0);
        AvifStillContainer.WriteHandler(ref writer);
        AvifStillContainer.WritePrimary(ref writer);
        var offset = WriteLocations(ref writer, lengths, descriptorLength, cancellationToken);
        WriteInformation(ref writer, lengths.Length, cancellationToken);
        WriteReferences(ref writer, lengths.Length, cancellationToken);
        WriteProperties(ref writer, layout, cancellationToken);
        writer.End(metadata);

        var media = writer.Begin("mdat"u8);
        PatchExtentPositions(ref writer, offset, descriptorLength, lengths);
        writer.Write(descriptor[..descriptorLength]);
        writer.Write(packets);
        writer.End(media);
        cancellationToken.ThrowIfCancellationRequested();
        return writer.Length;
    }

    /// <summary>Writes one explicitly sized extent for the grid descriptor and for every coded tile.</summary>
    /// <param name="writer">The AVIF box writer.</param>
    /// <param name="lengths">The lengths of the coded tiles.</param>
    /// <param name="descriptorLength">The byte count of the derived item.</param>
    /// <param name="cancellationToken">Cancels between tiles.</param>
    /// <returns>The position of the first extent offset.</returns>
    private static int WriteLocations(ref AvifBoxWriter writer, ReadOnlySpan<int> lengths, int descriptorLength, CancellationToken cancellationToken)
    {
        var box = writer.Begin("iloc"u8);
        writer.UInt32(0);
        writer.Byte(ExtentWidths);
        writer.Byte(0);
        writer.UInt16((ushort)(lengths.Length + 1));
        var firstOffset = writer.Length + (LocationBytes - sizeof(ulong));
        WriteLocation(ref writer, AvifStillContainer.Item, descriptorLength);
        for (var tile = 0; tile < lengths.Length; tile++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteLocation(ref writer, (ushort)(FirstTile + tile), lengths[tile]);
        }

        writer.End(box);
        return firstOffset;
    }

    /// <summary>Records an item with one file-relative, locally stored extent.</summary>
    /// <param name="writer">The AVIF box writer.</param>
    /// <param name="identifier">The item identifier.</param>
    /// <param name="length">The compressed item or descriptor byte count.</param>
    private static void WriteLocation(ref AvifBoxWriter writer, ushort identifier, int length)
    {
        writer.UInt16(identifier);
        writer.UInt16(0);
        writer.UInt16(1);
        writer.UInt32(0);
        writer.UInt32((uint)length);
    }

    /// <summary>Describes the visible grid and its hidden coded tiles.</summary>
    /// <param name="writer">The AVIF box writer.</param>
    /// <param name="count">The number of coded tiles.</param>
    /// <param name="cancellationToken">Cancels between tiles.</param>
    private static void WriteInformation(ref AvifBoxWriter writer, int count, CancellationToken cancellationToken)
    {
        var information = writer.Begin("iinf"u8);
        writer.UInt32(0);
        writer.UInt16((ushort)(count + 1));
        AvifStillContainer.WriteItem(ref writer, AvifStillContainer.Item, "grid"u8, hidden: false);
        for (var tile = 0; tile < count; tile++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AvifStillContainer.WriteItem(ref writer, (ushort)(FirstTile + tile), "av01"u8, hidden: true);
        }

        writer.End(information);
    }

    /// <summary>Associates the coded tiles with the grid in HEIF derivation order.</summary>
    /// <param name="writer">The AVIF box writer.</param>
    /// <param name="count">The number of tiles.</param>
    /// <param name="cancellationToken">Cancels between tile references.</param>
    private static void WriteReferences(ref AvifBoxWriter writer, int count, CancellationToken cancellationToken)
    {
        var references = writer.Begin("iref"u8);
        writer.UInt32(0);
        var derived = writer.Begin("dimg"u8);
        writer.UInt16(AvifStillContainer.Item);
        writer.UInt16((ushort)count);
        for (var tile = 0; tile < count; tile++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.UInt16((ushort)(FirstTile + tile));
        }

        writer.End(derived);
        writer.End(references);
    }

    /// <summary>Shares codec and colour properties across all tiles while marking the clipped grid dimensions separately.</summary>
    /// <param name="writer">The AVIF box writer.</param>
    /// <param name="layout">The grid dimensions and reference count.</param>
    /// <param name="cancellationToken">Cancels between associations.</param>
    private static void WriteProperties(ref AvifBoxWriter writer, AvifGridLayout layout, CancellationToken cancellationToken)
    {
        var properties = writer.Begin("iprp"u8);
        var definitions = writer.Begin("ipco"u8);
        AvifStillContainer.WriteExtents(ref writer, new(AvifGridLayout.TileSide, AvifGridLayout.TileSide));
        AvifStillContainer.WritePixels(ref writer);
        AvifStillContainer.WriteConfiguration(ref writer);
        AvifStillContainer.WriteColour(ref writer);
        AvifStillContainer.WriteExtents(ref writer, layout.Size);
        writer.End(definitions);

        var associations = writer.Begin("ipma"u8);
        writer.UInt32(0);
        writer.UInt32((uint)(layout.Count + 1));
        writer.UInt16(AvifStillContainer.Item);
        writer.Write([0x03, 0x05, 0x02, 0x04]);
        for (var tile = 0; tile < layout.Count; tile++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.UInt16((ushort)(FirstTile + tile));
            writer.Write([0x04, 0x01, 0x02, 0x83, 0x04]);
        }

        writer.End(associations);
        writer.End(properties);
    }

    /// <summary>Relocates the derived item and all tile extents to the actual media payload positions.</summary>
    /// <param name="writer">The file writer positioned at the first media byte.</param>
    /// <param name="offset">The first location field to patch.</param>
    /// <param name="descriptorLength">The grid descriptor byte count.</param>
    /// <param name="lengths">The consecutive tile item lengths.</param>
    private static void PatchExtentPositions(ref AvifBoxWriter writer, int offset, int descriptorLength, ReadOnlySpan<int> lengths)
    {
        var position = writer.Length;
        writer.SetUInt32(offset, (uint)position);
        position += descriptorLength;
        foreach (var length in lengths)
        {
            offset += LocationBytes;
            writer.SetUInt32(offset, (uint)position);
            position += length;
        }
    }
}
