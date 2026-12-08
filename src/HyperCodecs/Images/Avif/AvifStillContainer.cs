// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Writes the one-item AVIF structure defined by AVIF v1.2 §9.1.1 and §9.1.2.</summary>
internal static class AvifStillContainer
{
    /// <summary>Space for file type, metadata, properties and the media box header.</summary>
    internal const int HeaderCapacity = 320;

    /// <summary>The only item identifier in the file.</summary>
    internal const ushort Item = 1;

    /// <summary>Version two and zero flags of the AV1 item information entry.</summary>
    private const uint ItemEntryVersion = 0x0200_0000;

    /// <summary>Four-byte extent offset and length fields for the item location.</summary>
    private const byte ExtentFieldSizes = 0x44;

    /// <summary>The reserved bytes and terminating zero of the picture handler name.</summary>
    private const int HandlerTailBytes = 13;

    /// <summary>The AV1 configuration-record marker and version one.</summary>
    private const byte ConfigurationVersion = 0x81;

    /// <summary>Eight-bit monochrome with the inferred subsampling flags set in the AV1 configuration.</summary>
    private const byte MonochromeConfiguration = 0x1C;

    /// <summary>The number of bits in the one luma channel.</summary>
    private const byte LumaDepth = 8;

    /// <summary>The CICP value for unspecified primaries, transfer function and matrix coefficients.</summary>
    private const ushort UnspecifiedCicp = 2;

    /// <summary>The full-range flag in the NCLX colour property.</summary>
    private const byte FullRange = 0x80;

    /// <summary>Wraps a complete AV1 image item in an AVIF file, with one extent relative to the file start.</summary>
    /// <param name="output">The destination buffer.</param>
    /// <param name="size">The visible primary item dimensions.</param>
    /// <param name="packet">The compressed AV1 image item.</param>
    /// <returns>The total file length in bytes.</returns>
    internal static int Write(Span<byte> output, ImageSize size, ReadOnlySpan<byte> packet)
    {
        var writer = new AvifBoxWriter(output);
        WriteFileType(ref writer);
        var metadata = writer.Begin("meta"u8);
        writer.UInt32(0);
        WriteHandler(ref writer);
        WritePrimary(ref writer);
        var extentOffset = WriteLocation(ref writer, packet.Length);
        WriteItemInformation(ref writer);
        WriteProperties(ref writer, size);
        writer.End(metadata);

        var mediaData = writer.Begin("mdat"u8);
        writer.SetUInt32(extentOffset, (uint)writer.Length);
        writer.Write(packet);
        writer.End(mediaData);
        return writer.Length;
    }

    /// <summary>Signals the brands listed for a Baseline Profile primary item in AVIF §8.2.</summary>
    /// <param name="writer">The file writer.</param>
    internal static void WriteFileType(ref AvifBoxWriter writer)
    {
        var box = writer.Begin("ftyp"u8);
        writer.Write("avif"u8);
        writer.UInt32(0);
        writer.Write("avifmif1miafMA1B"u8);
        writer.End(box);
    }

    /// <summary>Identifies the file-level metadata as an image item collection.</summary>
    /// <param name="writer">The file writer.</param>
    internal static void WriteHandler(ref AvifBoxWriter writer)
    {
        var box = writer.Begin("hdlr"u8);
        writer.UInt32(0);
        writer.UInt32(0);
        writer.Write("pict"u8);
        writer.Zero(HandlerTailBytes);
        writer.End(box);
    }

    /// <summary>Marks the file's one coded item as its primary image.</summary>
    /// <param name="writer">The file writer.</param>
    internal static void WritePrimary(ref AvifBoxWriter writer)
    {
        var box = writer.Begin("pitm"u8);
        writer.UInt32(0);
        writer.UInt16(Item);
        writer.End(box);
    }

    /// <summary>Writes the spatial extents of a coded or derived item.</summary>
    /// <param name="writer">The file writer.</param>
    /// <param name="size">The untransformed item dimensions.</param>
    internal static void WriteExtents(ref AvifBoxWriter writer, ImageSize size)
    {
        var extents = writer.Begin("ispe"u8);
        writer.UInt32(0);
        writer.UInt32((uint)size.Width);
        writer.UInt32((uint)size.Height);
        writer.End(extents);
    }

    /// <summary>Writes the eight-bit monochrome pixel depth.</summary>
    /// <param name="writer">The file writer.</param>
    internal static void WritePixels(ref AvifBoxWriter writer)
    {
        var pixels = writer.Begin("pixi"u8);
        writer.UInt32(0);
        writer.Byte(1);
        writer.Byte(LumaDepth);
        writer.End(pixels);
    }

    /// <summary>Writes an unprotected item information entry.</summary>
    /// <param name="writer">The file writer.</param>
    /// <param name="identifier">The item's 16-bit identifier.</param>
    /// <param name="type">The coded or derived item type.</param>
    /// <param name="hidden">Whether this item is not displayed independently.</param>
    internal static void WriteItem(ref AvifBoxWriter writer, ushort identifier, ReadOnlySpan<byte> type, bool hidden)
    {
        var entry = writer.Begin("infe"u8);
        writer.UInt32(ItemEntryVersion | (hidden ? 1U : 0U));
        writer.UInt16(identifier);
        writer.UInt16(0);
        writer.Write(type);
        writer.Byte(0);
        writer.End(entry);
    }

    /// <summary>Writes an AV1 configuration matching the sequence header stored in the item.</summary>
    /// <param name="writer">The file writer.</param>
    internal static void WriteConfiguration(ref AvifBoxWriter writer)
    {
        var configuration = writer.Begin("av1C"u8);
        writer.Byte(ConfigurationVersion);
        writer.Byte(Av1StillHeaderWriter.SequenceLevel);
        writer.Byte(MonochromeConfiguration);
        writer.Byte(0);
        writer.End(configuration);
    }

    /// <summary>Signals full-range luma, with unspecified colourimetry matching the sequence header.</summary>
    /// <param name="writer">The file writer.</param>
    internal static void WriteColour(ref AvifBoxWriter writer)
    {
        var colour = writer.Begin("colr"u8);
        writer.Write("nclx"u8);
        writer.UInt16(UnspecifiedCicp);
        writer.UInt16(UnspecifiedCicp);
        writer.UInt16(UnspecifiedCicp);
        writer.Byte(FullRange);
        writer.End(colour);
    }

    /// <summary>Writes a version-zero item location box with one explicit file-relative extent.</summary>
    /// <param name="writer">The file writer.</param>
    /// <param name="length">The length of the AV1 item in bytes.</param>
    /// <returns>The position of the extent offset to patch at the start of the media payload.</returns>
    private static int WriteLocation(ref AvifBoxWriter writer, int length)
    {
        var box = writer.Begin("iloc"u8);
        writer.UInt32(0);
        writer.Byte(ExtentFieldSizes);
        writer.Byte(0);
        writer.UInt16(1);
        writer.UInt16(Item);
        writer.UInt16(0);
        writer.UInt16(1);
        var offset = writer.Length;
        writer.UInt32(0);
        writer.UInt32((uint)length);
        writer.End(box);
        return offset;
    }

    /// <summary>Describes item one as an unprotected AV1 coded image.</summary>
    /// <param name="writer">The file writer.</param>
    private static void WriteItemInformation(ref AvifBoxWriter writer)
    {
        var box = writer.Begin("iinf"u8);
        writer.UInt32(0);
        writer.UInt16(1);
        WriteItem(ref writer, Item, "av01"u8, hidden: false);
        writer.End(box);
    }

    /// <summary>Writes and associates dimensions, pixel depth, AV1 configuration and colour information.</summary>
    /// <param name="writer">The file writer.</param>
    /// <param name="size">The decoded item dimensions.</param>
    private static void WriteProperties(ref AvifBoxWriter writer, ImageSize size)
    {
        var properties = writer.Begin("iprp"u8);
        var container = writer.Begin("ipco"u8);
        WriteExtents(ref writer, size);
        WritePixels(ref writer);
        WriteConfiguration(ref writer);
        WriteColour(ref writer);
        writer.End(container);
        WriteAssociations(ref writer);
        writer.End(properties);
    }

    /// <summary>Associates all four properties with item one and marks the AV1 configuration as essential.</summary>
    /// <param name="writer">The file writer.</param>
    private static void WriteAssociations(ref AvifBoxWriter writer)
    {
        var associations = writer.Begin("ipma"u8);
        writer.UInt32(0);
        writer.UInt32(1);
        writer.UInt16(Item);
        writer.Write([0x04, 0x01, 0x02, 0x83, 0x04]);
        writer.End(associations);
    }
}
