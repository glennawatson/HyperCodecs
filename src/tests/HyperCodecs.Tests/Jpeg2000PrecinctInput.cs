// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Places the released grayscale codeword in the last of four LL precincts.</summary>
internal static class Jpeg2000PrecinctInput
{
    /// <summary>The Xsiz offset after SOC, SIZ, Lsiz and Rsiz.</summary>
    private const int ImageEnd = sizeof(uint) + sizeof(ushort) + sizeof(ushort);

    /// <summary>The size of the X and Y SIZ field pair.</summary>
    private const int CoordinatePair = sizeof(uint) + sizeof(uint);

    /// <summary>The offset of Psot from the first tile marker.</summary>
    private const int TilePartLength = sizeof(uint) + sizeof(ushort);

    /// <summary>The default coding style marker.</summary>
    private const ushort CodingMarker = 0xFF52;

    /// <summary>The nominal explicit precinct dimensions before clipping.</summary>
    private const byte PrecinctExponents = 0x76;

    /// <summary>The number of empty packets before the final precinct.</summary>
    private const int EmptyPackets = 3;

    /// <summary>Builds a clipped two-by-two precinct partition from an original zero-level codestream.</summary>
    /// <param name="source">The original grayscale codestream.</param>
    /// <param name="defaultSizes">Whether to cross the absolute default-precinct boundary.</param>
    /// <param name="resolutionFirst">Whether to write RLCP progression instead of LRCP.</param>
    /// <param name="token">Cancels constructing the sample.</param>
    /// <returns>The codestream and the position of the nonempty precinct.</returns>
    internal static Jpeg2000PrecinctInputSample Build(ReadOnlySpan<byte> source, bool defaultSizes, bool resolutionFirst, CancellationToken token)
    {
        var layout = Jpeg2000Header.ReadSize(source);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, token);
        var cursor = main.FirstTile;
        var tile = Jpeg2000Header.ReadTilePart(source, ref cursor, 1, token);
        var tableBytes = defaultSizes ? 0 : 1;
        var data = new byte[source.Length + tableBytes + EmptyPackets];
        var coding = CopyHeader(source, data, layout.Position, tile.Offset, tableBytes, PrecinctExponents, resolutionFirst);
        var precinct = defaultSizes
            ? new ImageSize(Jpeg2000PrecinctSizes.DefaultSide, Jpeg2000PrecinctSizes.DefaultSide)
            : Jpeg2000PrecinctSizes.Read([PrecinctExponents], 0, explicitSizes: true).Get(0);
        var prefix = new ImageSize(1, defaultSizes ? 1 : precinct.Height >> 1);
        var size = new ImageSize(prefix.Width + layout.Size.Width, prefix.Height + layout.Size.Height);
        WriteCoordinates(data, precinct, prefix, size);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(main.FirstTile + tableBytes + TilePartLength), (uint)(cursor - main.FirstTile + EmptyPackets));
        var firstPacket = tile.Offset + tableBytes;
        source[tile.Offset..].CopyTo(data.AsSpan(firstPacket + EmptyPackets));
        return new(data, size, prefix, coding, firstPacket);
    }

    /// <summary>Builds an LL codestream with one empty precinct per sample.</summary>
    /// <param name="source">The original grayscale codestream supplying the image header.</param>
    /// <param name="token">Cancels constructing the sample.</param>
    /// <returns>The codestream with a one-byte empty packet for each pixel.</returns>
    internal static byte[] BuildEmpty(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var layout = Jpeg2000Header.ReadSize(source);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, token);
        var cursor = main.FirstTile;
        var tile = Jpeg2000Header.ReadTilePart(source, ref cursor, 1, token);
        var packets = layout.Size.Width * layout.Size.Height;
        var data = new byte[tile.Offset + 1 + packets + sizeof(ushort)];
        _ = CopyHeader(source, data, layout.Position, tile.Offset, 1, 0, resolutionFirst: false);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(main.FirstTile + 1 + TilePartLength), (uint)(tile.Offset - main.FirstTile + packets));
        source[^sizeof(ushort)..].CopyTo(data.AsSpan(data.Length - sizeof(ushort)));
        return data;
    }

    /// <summary>Truncates the final precinct header without truncating the tile-part or codestream delimiter.</summary>
    /// <param name="source">The original grayscale codestream supplying the image header.</param>
    /// <param name="token">Cancels constructing the sample.</param>
    /// <returns>The truncated precinct grid.</returns>
    internal static byte[] BuildMissingPacket(ReadOnlySpan<byte> source, CancellationToken token)
    {
        var data = BuildEmpty(source, token);
        var layout = Jpeg2000Header.ReadSize(data);
        var main = Jpeg2000Header.ReadMainHeader(data, layout, token);
        var size = data.AsSpan(main.FirstTile + TilePartLength);
        BinaryPrimitives.WriteUInt32BigEndian(size, 0);
        var lastPacket = data.Length - sizeof(ushort) - 1;
        data.AsSpan(lastPacket + 1, sizeof(ushort)).CopyTo(data.AsSpan(lastPacket));
        return data[..^1];
    }

    /// <summary>Finds the COD marker after SIZ in a known fixture.</summary>
    /// <param name="source">The generated codestream.</param>
    /// <param name="cursor">The first marker after SIZ.</param>
    /// <returns>The location of the COD marker.</returns>
    internal static int FindCoding(ReadOnlySpan<byte> source, int cursor)
    {
        while (BinaryPrimitives.ReadUInt16BigEndian(source[cursor..]) != CodingMarker)
        {
            cursor += sizeof(ushort) + BinaryPrimitives.ReadUInt16BigEndian(source[(cursor + sizeof(ushort))..]);
        }

        return cursor;
    }

    /// <summary>Copies the header, optionally extending COD with a precinct table.</summary>
    /// <param name="source">The original codestream.</param>
    /// <param name="output">The generated codestream.</param>
    /// <param name="start">The first marker after SIZ.</param>
    /// <param name="firstPacket">The first packet immediately after SOD.</param>
    /// <param name="extra">The number of bytes to append to COD.</param>
    /// <param name="exponents">The precinct dimensions when the COD table is present.</param>
    /// <param name="resolutionFirst">Whether to write RLCP progression.</param>
    /// <returns>The COD payload position.</returns>
    private static int CopyHeader(ReadOnlySpan<byte> source, Span<byte> output, int start, int firstPacket, int extra, byte exponents, bool resolutionFirst)
    {
        var lengthPosition = FindCoding(source, start) + sizeof(ushort);
        var size = BinaryPrimitives.ReadUInt16BigEndian(source[lengthPosition..]);
        var end = lengthPosition + size;
        var coding = lengthPosition + sizeof(ushort);
        source[..end].CopyTo(output);
        source[end..firstPacket].CopyTo(output[(end + extra)..]);
        BinaryPrimitives.WriteUInt16BigEndian(output[lengthPosition..], (ushort)(size + extra));
        output[coding] = (byte)extra;
        output[coding + 1] = resolutionFirst ? (byte)1 : (byte)0;
        if (extra != 0)
        {
            output[end] = exponents;
        }

        return coding;
    }

    /// <summary>Moves the image origin so the last precinct starts at the grid intersection.</summary>
    /// <param name="output">The codestream beginning with SIZ.</param>
    /// <param name="precinct">The nominal precinct dimensions.</param>
    /// <param name="prefix">The empty samples before the final precinct.</param>
    /// <param name="size">The total image dimensions.</param>
    private static void WriteCoordinates(Span<byte> output, ImageSize precinct, ImageSize prefix, ImageSize size)
    {
        const int TileSizePair = 2;
        const int TileOriginPair = 3;
        var left = (uint)(precinct.Width - prefix.Width);
        var top = (uint)(precinct.Height - prefix.Height);
        var fields = output[ImageEnd..];
        WritePair(fields, left + (uint)size.Width, top + (uint)size.Height);
        WritePair(fields[CoordinatePair..], left, top);
        WritePair(fields[(TileSizePair * CoordinatePair)..], (uint)size.Width, (uint)size.Height);
        WritePair(fields[(TileOriginPair * CoordinatePair)..], left, top);
    }

    /// <summary>Writes two consecutive SIZ coordinates.</summary>
    /// <param name="fields">The first coordinate field.</param>
    /// <param name="x">The horizontal value.</param>
    /// <param name="y">The vertical value.</param>
    private static void WritePair(Span<byte> fields, uint x, uint y)
    {
        BinaryPrimitives.WriteUInt32BigEndian(fields, x);
        BinaryPrimitives.WriteUInt32BigEndian(fields[sizeof(uint)..], y);
    }
}
