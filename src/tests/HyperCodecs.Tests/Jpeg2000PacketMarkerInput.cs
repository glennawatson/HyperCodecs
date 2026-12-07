// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Writes packet delimiters into the original generated four-precinct codestream.</summary>
internal static class Jpeg2000PacketMarkerInput
{
    /// <summary>The SOP marker, followed by its length field.</summary>
    private const uint StartSegment = 0xFF91_0004;

    /// <summary>The size of a complete SOP segment.</summary>
    private const int StartBytes = sizeof(uint) + sizeof(ushort);

    /// <summary>The EPH delimiter.</summary>
    private const ushort EndHeader = 0xFF92;

    /// <summary>The number of precinct packets in the generated grid.</summary>
    private const int PacketCount = 4;

    /// <summary>The offset of Psot from SOT.</summary>
    private const int TileLength = sizeof(uint) + sizeof(ushort);

    /// <summary>Wraps the four packets without changing the bodies or coding passes.</summary>
    /// <param name="source">The released codestream with one original LL code-block.</param>
    /// <param name="progression">The progression value to write to COD.</param>
    /// <param name="markers">The markers to write around the packets.</param>
    /// <param name="omitFirst">Whether to omit the first SOP while leaving it permitted by COD.</param>
    /// <param name="token">Cancels sample construction.</param>
    /// <returns>The marked codestream and offsets suitable for mutation tests.</returns>
    internal static Jpeg2000PacketMarkerInputSample Build(ReadOnlySpan<byte> source, Jpeg2000Progression progression, Jpeg2000PacketMarkers markers, bool omitFirst, CancellationToken token)
    {
        var sample = Jpeg2000PrecinctInput.Build(source, defaultSizes: false, resolutionFirst: false, token);
        var main = ReadMain(sample.Data, token);
        var start = (markers & Jpeg2000PacketMarkers.Start) != 0;
        var end = (markers & Jpeg2000PacketMarkers.EndHeader) != 0;
        var extra = (start ? (PacketCount - (omitFirst ? 1 : 0)) * StartBytes : 0) + (end ? PacketCount * sizeof(ushort) : 0);
        var output = new byte[sample.Data.Length + extra];
        sample.Data.AsSpan(0, sample.FirstPacket).CopyTo(output);
        output[sample.Coding] |= (byte)markers;
        output[sample.Coding + 1] = (byte)progression;
        BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(main.FirstTile + TileLength), output.Length - main.FirstTile - sizeof(ushort));
        WritePackets(sample.Data.AsSpan(sample.FirstPacket), output.AsSpan(sample.FirstPacket), markers, omitFirst, PacketCount, ReadHeaderLength(source, token), token);
        var firstStart = start ? sample.FirstPacket + (omitFirst ? 1 + (end ? sizeof(ushort) : 0) : 0) : -1;
        var firstEnd = end ? sample.FirstPacket + 1 + (start && !omitFirst ? StartBytes : 0) : -1;
        return new(output, sample.Coding, firstStart, firstEnd);
    }

    /// <summary>Adds SOP and EPH to every packet of a sparse grid of single-sample precincts.</summary>
    /// <param name="source">The original grayscale fixture.</param>
    /// <param name="token">Cancels building the sample.</param>
    /// <returns>A codestream with no code-block bodies.</returns>
    internal static byte[] BuildEmpty(ReadOnlySpan<byte> source, CancellationToken token)
    {
        const Jpeg2000PacketMarkers Markers = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader;
        var data = Jpeg2000PrecinctInput.BuildEmpty(source, token);
        var main = ReadMain(data, token);
        var cursor = main.FirstTile;
        var tile = Jpeg2000Header.ReadTilePart(data, ref cursor, 1, token);
        var output = new byte[data.Length + (tile.Length * (StartBytes + sizeof(ushort)))];
        data.AsSpan(0, tile.Offset).CopyTo(output);
        var coding = Jpeg2000PrecinctInput.FindCoding(data, Jpeg2000Header.ReadSize(data).Position) + sizeof(uint);
        output[coding] |= (byte)Markers;
        BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(main.FirstTile + TileLength), output.Length - main.FirstTile - sizeof(ushort));
        WritePackets(data.AsSpan(tile.Offset), output.AsSpan(tile.Offset), Markers, omitFirst: false, tile.Length, 1, token);
        return output;
    }

    /// <summary>Reads the original main header.</summary>
    /// <param name="source">The raw codestream.</param>
    /// <param name="token">Cancels marker parsing.</param>
    /// <returns>The original header layout.</returns>
    private static Jpeg2000HeaderMain ReadMain(ReadOnlySpan<byte> source, CancellationToken token) =>
        Jpeg2000Header.ReadMainHeader(source, Jpeg2000Header.ReadSize(source), token);

    /// <summary>Reads the header length of the fixture's only nonempty packet.</summary>
    /// <param name="source">The raw codestream.</param>
    /// <param name="token">Cancels marker parsing.</param>
    /// <returns>The offset of the body relative to the packet.</returns>
    private static int ReadHeaderLength(ReadOnlySpan<byte> source, CancellationToken token) =>
        Jpeg2000SingleBlockFixture.Read(source, token).Contribution.Offset;

    /// <summary>Moves packet headers and inserts the permitted SOP and required EPH.</summary>
    /// <param name="source">The original packets followed by EOC.</param>
    /// <param name="output">The packet area of the generated codestream.</param>
    /// <param name="markers">The marker flags from COD.</param>
    /// <param name="omitFirst">Whether to omit SOP on packet zero.</param>
    /// <param name="count">The number of packet headers to copy.</param>
    /// <param name="lastHeader">The length of the nonempty packet header.</param>
    /// <param name="token">Cancels writing the packets.</param>
    private static void WritePackets(
        ReadOnlySpan<byte> source,
        Span<byte> output,
        Jpeg2000PacketMarkers markers,
        bool omitFirst,
        int count,
        int lastHeader,
        CancellationToken token)
    {
        for (var packet = 0; packet < count; packet++)
        {
            token.ThrowIfCancellationRequested();
            if ((markers & Jpeg2000PacketMarkers.Start) != 0 && (packet != 0 || !omitFirst))
            {
                BinaryPrimitives.WriteUInt32BigEndian(output, StartSegment);
                BinaryPrimitives.WriteUInt16BigEndian(output[sizeof(uint)..], unchecked((ushort)packet));
                output = output[StartBytes..];
            }

            var header = packet == count - 1 ? lastHeader : 1;
            source[..header].CopyTo(output);
            output = output[header..];
            source = source[header..];
            if ((markers & Jpeg2000PacketMarkers.EndHeader) == 0)
            {
                continue;
            }

            BinaryPrimitives.WriteUInt16BigEndian(output, EndHeader);
            output = output[sizeof(ushort)..];
        }

        source.CopyTo(output);
    }
}
