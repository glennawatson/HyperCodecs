// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds small baseline codestreams and splices marker segments into their headers.</summary>
internal static class Jpeg2000HeaderInput
{
    /// <summary>The offset of Rsiz in a codestream.</summary>
    internal const int CapabilitiesOffset = 6;

    /// <summary>The offset of the first component's Ssiz byte in a codestream.</summary>
    internal const int FirstPrecisionOffset = 0x2A;

    /// <summary>The offset of SOT in a one-pixel RGB baseline codestream.</summary>
    internal const int TilePartOffset = 71;

    /// <summary>The offset of the first byte after SOT in a one-pixel RGB baseline codestream.</summary>
    internal const int TileHeaderOffset = TilePartOffset + 12;

    /// <summary>The offset of the COD length field in a one-pixel RGB baseline codestream.</summary>
    internal const int CodingOffset = 53;

    /// <summary>The offset of the QCD length field in a one-pixel RGB baseline codestream.</summary>
    internal const int QuantizationOffset = 67;

    /// <summary>The offset of the Psot field of the first tile-part.</summary>
    internal const int TilePartSizeOffset = TilePartOffset + 6;

    /// <summary>The bytes of a marker code and its length field.</summary>
    internal const int HeaderBytes = 4;

    /// <summary>The bytes of SOT with its length field.</summary>
    private const int TileHeaderBytes = 12;

    /// <summary>The offset of Psot from the start of SOT.</summary>
    private const int TileSizeField = 6;

    /// <summary>Encodes a one-pixel RGB codestream with one tile and one tile-part.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    internal static byte[] Baseline(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeCodestream([0x80, 0x80, 0x80, 0x00], new(1, 1), writer, token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Writes a marker segment.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="body">The payload after the length field.</param>
    /// <returns>The marker, length and payload.</returns>
    internal static byte[] Segment(ushort marker, params byte[] body)
    {
        var result = new byte[body.Length + HeaderBytes];
        BinaryPrimitives.WriteUInt16BigEndian(result, marker);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(sizeof(ushort)), (ushort)(body.Length + sizeof(ushort)));
        body.CopyTo(result, HeaderBytes);
        return result;
    }

    /// <summary>Inserts bytes at a position.</summary>
    /// <param name="data">The original bytes.</param>
    /// <param name="offset">The position of the insertion.</param>
    /// <param name="inserted">The bytes to add.</param>
    /// <returns>The longer array.</returns>
    internal static byte[] Insert(byte[] data, int offset, ReadOnlySpan<byte> inserted) => [.. data.AsSpan(0, offset), .. inserted, .. data.AsSpan(offset)];

    /// <summary>Adds a marker segment to the main header, before the first SOT.</summary>
    /// <param name="data">The codestream.</param>
    /// <param name="marker">The marker code.</param>
    /// <param name="body">The payload.</param>
    /// <returns>The longer codestream.</returns>
    internal static byte[] AddMain(byte[] data, ushort marker, params byte[] body) => Insert(data, TilePart(data), Segment(marker, body));

    /// <summary>Finds the first SOT of a codestream.</summary>
    /// <param name="data">The codestream.</param>
    /// <returns>The offset of the first tile-part.</returns>
    internal static int TilePart(byte[] data) => data.AsSpan().IndexOf<byte>([0xFF, 0x90, 0x00, 0x0A]);

    /// <summary>Adds a marker segment to the main header and tile-part header, keeping Psot correct.</summary>
    /// <param name="data">The codestream from <see cref="Baseline"/>, possibly with main-header additions after it.</param>
    /// <param name="marker">The marker code.</param>
    /// <param name="body">The payload.</param>
    /// <returns>The longer codestream.</returns>
    internal static byte[] AddTile(byte[] data, ushort marker, params byte[] body)
    {
        var segment = Segment(marker, body);
        var start = TilePart(data);
        var result = Insert(data, start + TileHeaderBytes, segment);
        var size = BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(start + TileSizeField));
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(start + TileSizeField), size + (uint)segment.Length);
        return result;
    }

    /// <summary>Reads SIZ from a codestream.</summary>
    /// <param name="data">The codestream.</param>
    /// <returns>The layout.</returns>
    internal static Jpeg2000HeaderLayout Layout(byte[] data) => Jpeg2000Header.ReadSize(data);
}
