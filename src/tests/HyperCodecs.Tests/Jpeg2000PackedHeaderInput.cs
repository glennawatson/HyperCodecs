// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Generates two differently patterned tiles with five layers and independently located packet headers.</summary>
internal static class Jpeg2000PackedHeaderInput
{
    /// <summary>The width of one tile.</summary>
    private const int TileWidth = 17;

    /// <summary>The image height.</summary>
    private const int Height = 9;

    /// <summary>The number of tiles across the image.</summary>
    private const int Tiles = 2;

    /// <summary>The number of packets before the first tile-part boundary.</summary>
    private const int FirstLayers = 3;

    /// <summary>The total number of layers per tile.</summary>
    private const int Layers = 5;

    /// <summary>The tile grid's Xsiz field in the generated main header.</summary>
    private const int WidthOffset = sizeof(ulong);

    /// <summary>The XTsiz field selecting the nominal tile width.</summary>
    private const int TileWidthOffset = WidthOffset + (sizeof(uint) * sizeof(uint));

    /// <summary>The index field in an SOT marker.</summary>
    private const int StartOfTilePartIndex = sizeof(uint);

    /// <summary>The byte count from SOT through its final field, before SOD.</summary>
    private const int StartOfTilePartBytes = 12;

    /// <summary>The T.800 EPH delimiter, which stays attached to the header.</summary>
    private const ushort EndOfPacketHeader = 0xFF92;

    /// <summary>Specifies where each packet header is stored.</summary>
    internal enum Placement
    {
        /// <summary>PPM marker segments in the main header.</summary>
        Main = 0,

        /// <summary>PPT segments alongside their packet bodies.</summary>
        Tile = 1,

        /// <summary>PPT segments in the first part, including headers for later parts.</summary>
        EarlierTile = 2,
    }

    /// <summary>Gets the native output size of the generated two-tile image.</summary>
    internal static ImageSize Size => new(TileWidth * Tiles, Height);

    /// <summary>Builds a codestream and its expected native samples without loading image fixtures.</summary>
    /// <param name="mode">The marker location for the packet headers.</param>
    /// <param name="marked">Whether to include EPH and optional SOP delimiters.</param>
    /// <param name="token">Cancels encoding the two tile bodies.</param>
    /// <returns>The encoded sample with its native reference.</returns>
    internal static Jpeg2000PackedHeaderInputSample Build(Placement mode, bool marked, CancellationToken token)
    {
        var expected = new int[Size.Width * Size.Height];
        var left = MakeTile(expected, 0, token);
        var right = MakeTile(expected, 1, token);
        var output = new ArrayBufferWriter<byte>();
        output.Write(left.Source.AsSpan(0, left.Block.FirstTile));
        var mainLength = output.WrittenCount;
        var parts = new Part[] { new(right, 0, 0, FirstLayers), new(left, 0, 0, FirstLayers), new(right, 1, FirstLayers, Layers), new(left, 1, FirstLayers, Layers) };
        var markerStarts = mode == Placement.Main ? WriteMainPacking(output, parts, marked) : default;
        foreach (ref readonly var part in parts.AsSpan())
        {
            WritePart(output, part, mode, marked);
        }

        output.Write(Jpeg2000EncodeHeaders.EndMarker);
        var data = output.WrittenSpan.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(WidthOffset), (uint)Size.Width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(TileWidthOffset), TileWidth);
        var coding = left.Block.Coding;
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(coding + sizeof(ushort)), Layers);
        if (marked)
        {
            data[coding] = (byte)(Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader);
        }

        return new(data, expected, mainLength, markerStarts);
    }

    /// <summary>Rewrites PPM as a single marker, optionally dropping or adding runs.</summary>
    /// <param name="sample">The generated two-marker PPM sample.</param>
    /// <param name="extraRun">Whether to append a zero-byte run rather than keeping only the first run.</param>
    /// <returns>A codestream whose PPM run count disagrees with the number of tile-parts.</returns>
    internal static byte[] ChangeMainRunCount(Jpeg2000PackedHeaderInputSample sample, bool extraRun)
    {
        const int PayloadOffset = sizeof(ushort) + 1;
        var data = sample.Data.AsSpan();
        var first = sample.Markers.First + sizeof(ushort);
        var second = sample.Markers.Second + sizeof(ushort);
        var firstLength = BinaryPrimitives.ReadUInt16BigEndian(data[first..]);
        var secondLength = BinaryPrimitives.ReadUInt16BigEndian(data[second..]);
        var runs = new ArrayBufferWriter<byte>();
        runs.Write(data[(second + PayloadOffset)..(second + secondLength)]);
        runs.Write(data[(first + PayloadOffset)..(first + firstLength)]);
        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(runs.WrittenSpan) + sizeof(uint);
        if (extraRun)
        {
            WriteUInt32(runs, 0);
            length = runs.WrittenCount;
        }

        var output = new ArrayBufferWriter<byte>();
        output.Write(data[..sample.MainLength]);
        WritePacking(output, Jpeg2000Header.MainPackedPackets, 0, runs.WrittenSpan[..length]);
        output.Write(data[(second + secondLength)..]);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Replaces the first tile-part's packet header markers without moving packet bodies.</summary>
    /// <param name="data">The generated codestream.</param>
    /// <param name="markers">The replacement PPT segments.</param>
    /// <param name="token">Cancels validating the codestream header.</param>
    /// <returns>The codestream with updated tile-part length and marker payloads.</returns>
    internal static byte[] ReplaceFirstTilePacking(ReadOnlySpan<byte> data, ReadOnlySpan<byte> markers, CancellationToken token)
    {
        var layout = Jpeg2000Header.ReadSize(data);
        var main = Jpeg2000Header.ReadMainHeader(data, layout, token);
        var cursor = main.FirstTile;
        var part = Jpeg2000Header.ReadTilePart(data, ref cursor, layout.Grid.Count, token);
        var insertion = main.FirstTile + StartOfTilePartBytes;
        var startData = part.Offset - sizeof(ushort);
        var output = new ArrayBufferWriter<byte>();
        output.Write(data[..insertion]);
        output.Write(markers);
        output.Write(data[startData..]);
        var result = output.WrittenSpan.ToArray();
        var length = (uint)(cursor - main.FirstTile - (startData - insertion) + markers.Length);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(main.FirstTile + StartOfTilePartIndex + sizeof(ushort)), length);
        return result;
    }

    /// <summary>Makes one authored grayscale code-block and writes its expected pixels into the combined image.</summary>
    /// <param name="expected">The final native image.</param>
    /// <param name="index">The raster tile index.</param>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>The complete one-tile codestream and block offsets.</returns>
    private static Tile MakeTile(Span<int> expected, ushort index, CancellationToken token)
    {
        const int TileDifference = 91;
        const int RowDifference = 11;
        const int ColumnDifference = 7;
        var samples = new int[TileWidth * Height];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < TileWidth; x++)
            {
                var sample = (byte)((index * TileDifference) + (y * RowDifference) + (x * ColumnDifference));
                samples[(y * TileWidth) + x] = sample;
                expected[(y * Size.Width) + (index * TileWidth) + x] = sample;
            }
        }

        var size = new ImageSize(TileWidth, Height);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))], Jpeg2000EncodingOptions.Default, writer, token);
        var bytes = writer.WrittenSpan.ToArray();
        return new(bytes, Jpeg2000SingleBlockFixture.Read(bytes, token), index);
    }

    /// <summary>Writes PPM in reverse marker order, splitting one Nppm run after its first full packet header.</summary>
    /// <param name="output">The destination main header.</param>
    /// <param name="parts">The tile-parts in codestream order.</param>
    /// <param name="marked">Whether to append EPH to each packet header.</param>
    /// <returns>The first and second marker positions.</returns>
    private static Jpeg2000PackedHeaderInputPositions WriteMainPacking(ArrayBufferWriter<byte> output, ReadOnlySpan<Part> parts, bool marked)
    {
        var payload = new ArrayBufferWriter<byte>();
        var headers = new ArrayBufferWriter<byte>();
        var split = 0;
        foreach (ref readonly var part in parts)
        {
            headers.Clear();
            WriteHeaders(headers, part.Tile, part.From, part.To, marked);
            WriteUInt32(payload, (uint)headers.WrittenCount);
            if (split == 0)
            {
                split = payload.WrittenCount + part.Tile.Block.Contribution.Offset + (marked ? sizeof(ushort) : 0);
            }

            payload.Write(headers.WrittenSpan);
        }

        var first = output.WrittenCount;
        WritePacking(output, Jpeg2000Header.MainPackedPackets, 1, payload.WrittenSpan[split..]);
        var second = output.WrittenCount;
        WritePacking(output, Jpeg2000Header.MainPackedPackets, 0, payload.WrittenSpan[..split]);
        return new(first, second);
    }

    /// <summary>Writes one tile-part with both contiguous and earlier-declared PPT layouts.</summary>
    /// <param name="output">The codestream writer.</param>
    /// <param name="part">The tile and layer interval carried by this part.</param>
    /// <param name="mode">The selected header placement.</param>
    /// <param name="marked">Whether to write the packet delimiters.</param>
    private static void WritePart(ArrayBufferWriter<byte> output, in Part part, Placement mode, bool marked)
    {
        var payload = new ArrayBufferWriter<byte>();
        if (mode == Placement.Tile || (mode == Placement.EarlierTile && part.Number == 0))
        {
            var end = mode == Placement.EarlierTile ? Layers : part.To;
            WriteTilePacking(payload, part.Tile, part.From, end, marked);
        }

        WriteUInt16(payload, 0xFF93);
        for (var layer = part.From; layer < part.To; layer++)
        {
            if (marked && layer != FirstLayers - 1)
            {
                WriteUInt32(payload, Jpeg2000PacketSequence.StartSegment);
                WriteUInt16(payload, (ushort)layer);
            }

            if (layer != 0)
            {
                continue;
            }

            var block = part.Tile.Block;
            payload.Write(part.Tile.Source.AsSpan(block.PacketStart + block.Contribution.Offset, block.Contribution.Length));
        }

        var header = output.GetSpan(StartOfTilePartBytes)[..StartOfTilePartBytes];
        part.Tile.Source.AsSpan(part.Tile.Block.FirstTile, StartOfTilePartBytes).CopyTo(header);
        BinaryPrimitives.WriteUInt16BigEndian(header[StartOfTilePartIndex..], part.Tile.Index);
        BinaryPrimitives.WriteUInt32BigEndian(header[(StartOfTilePartIndex + sizeof(ushort))..], (uint)(StartOfTilePartBytes + payload.WrittenCount));
        header[^sizeof(ushort)] = part.Number;
        header[^1] = Tiles;
        output.Advance(StartOfTilePartBytes);
        output.Write(payload.WrittenSpan);
    }

    /// <summary>Packs the first header separately and emits the segments in reverse index order.</summary>
    /// <param name="output">The tile header writer.</param>
    /// <param name="tile">The original inline packet.</param>
    /// <param name="from">The first layer declared in this header.</param>
    /// <param name="to">The exclusive end of the layer range.</param>
    /// <param name="marked">Whether to append EPH.</param>
    private static void WriteTilePacking(ArrayBufferWriter<byte> output, in Tile tile, int from, int to, bool marked)
    {
        var headers = new ArrayBufferWriter<byte>();
        WriteHeaders(headers, tile, from + 1, to, marked);
        WritePacking(output, Jpeg2000Header.TilePackedPackets, 1, headers.WrittenSpan);
        headers.Clear();
        WriteHeaders(headers, tile, from, from + 1, marked);
        WritePacking(output, Jpeg2000Header.TilePackedPackets, 0, headers.WrittenSpan);
    }

    /// <summary>Writes packet headers without bodies or SOP.</summary>
    /// <param name="output">The destination for contiguous packed headers.</param>
    /// <param name="tile">The block with its authored packet header.</param>
    /// <param name="from">The first packet layer.</param>
    /// <param name="to">The exclusive end of the packet layer range.</param>
    /// <param name="marked">Whether to write EPH.</param>
    private static void WriteHeaders(ArrayBufferWriter<byte> output, in Tile tile, int from, int to, bool marked)
    {
        for (var layer = from; layer < to; layer++)
        {
            if (layer == 0)
            {
                output.Write(tile.Source.AsSpan(tile.Block.PacketStart, tile.Block.Contribution.Offset));
            }
            else
            {
                output.Write<byte>([0]);
            }

            if (marked)
            {
                WriteUInt16(output, EndOfPacketHeader);
            }
        }
    }

    /// <summary>Writes a packed packet header marker.</summary>
    /// <param name="output">The codestream writer.</param>
    /// <param name="marker">The PPM or PPT marker code.</param>
    /// <param name="index">The ordinal within the enclosing header.</param>
    /// <param name="payload">The packet header data.</param>
    private static void WritePacking(ArrayBufferWriter<byte> output, ushort marker, byte index, ReadOnlySpan<byte> payload)
    {
        WriteUInt16(output, marker);
        WriteUInt16(output, (ushort)(sizeof(ushort) + 1 + payload.Length));
        output.Write([index]);
        output.Write(payload);
    }

    /// <summary>Appends an unsigned marker or index in network order.</summary>
    /// <param name="output">The destination buffer.</param>
    /// <param name="value">The unsigned value.</param>
    private static void WriteUInt16(ArrayBufferWriter<byte> output, ushort value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(output.GetSpan(sizeof(ushort)), value);
        output.Advance(sizeof(ushort));
    }

    /// <summary>Appends a packed run length in network order.</summary>
    /// <param name="output">The destination buffer.</param>
    /// <param name="value">The unsigned value.</param>
    private static void WriteUInt32(ArrayBufferWriter<byte> output, uint value)
    {
        BinaryPrimitives.WriteUInt32BigEndian(output.GetSpan(sizeof(uint)), value);
        output.Advance(sizeof(uint));
    }

    /// <summary>The encoded single-block tile.</summary>
    /// <param name="Source">The original generated codestream.</param>
    /// <param name="Block">The parsed block offsets.</param>
    /// <param name="Index">The tile's raster index in the combined image.</param>
    private readonly record struct Tile(byte[] Source, Jpeg2000SingleBlockFixtureBlock Block, ushort Index);

    /// <summary>The tile and quality layers carried in a single part.</summary>
    /// <param name="Tile">The original tile.</param>
    /// <param name="Number">The part ordinal within its tile.</param>
    /// <param name="From">The first packet layer.</param>
    /// <param name="To">The exclusive upper layer bound.</param>
    private readonly record struct Part(Tile Tile, byte Number, int From, int To);
}
