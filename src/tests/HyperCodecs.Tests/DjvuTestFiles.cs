// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Builds small DjVu documents for tests.</summary>
internal static class DjvuTestFiles
{
    /// <summary>The width of the sample striped mask.</summary>
    internal const ushort MaskWidth = 8;

    /// <summary>The number of one-row stripes in the sample mask.</summary>
    internal const ushort MaskRows = 2;

    /// <summary>The length of an IFF chunk header.</summary>
    private const int ChunkHeaderLength = sizeof(uint) + sizeof(uint);

    /// <summary>Constructs an INFO chunk for the supplied stored dimensions.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height.</param>
    /// <returns>The complete chunk.</returns>
    internal static byte[] CreateInformation(ushort width, ushort height)
    {
        Span<byte> payload = [0, 0, 0, 0, 0x1A, 0, 0x2C, 1, 0x16, 1];
        BinaryPrimitives.WriteUInt16BigEndian(payload, width);
        BinaryPrimitives.WriteUInt16BigEndian(payload[sizeof(ushort)..], height);
        return CreateChunk("INFO"u8, payload);
    }

    /// <summary>Creates the Smmr payload of the two-stripe sample: one horizontal black row, then an all-white row.</summary>
    /// <param name="flags">The MMR header flags.</param>
    /// <returns>The payload.</returns>
    internal static byte[] CreateStripedPayload(byte flags) =>
    [
        (byte)'M', (byte)'M', (byte)'R', flags, 0, (byte)MaskWidth, 0, (byte)MaskRows,
        0, 1,
        0, 0, 0, 0x03, 0x26, 0xA2, 0x80,
        0, 0, 0, 1, 0x80,
    ];

    /// <summary>Creates a two-stripe page: one horizontal black row, then an all-white vertical-zero row.</summary>
    /// <param name="flags">The MMR header flags.</param>
    /// <returns>The page form.</returns>
    internal static byte[] CreateStripedPage(byte flags) =>
        CreateForm("DJVU"u8, CreateInformation(MaskWidth, MaskRows), CreateChunk("Smmr"u8, CreateStripedPayload(flags)));

    /// <summary>Creates a page of the sample dimensions holding the given chunks after INFO.</summary>
    /// <param name="chunks">The chunks to follow INFO.</param>
    /// <returns>The page form.</returns>
    internal static byte[] CreatePage(params byte[][] chunks) =>
        CreateForm("DJVU"u8, [CreateInformation(MaskWidth, MaskRows), .. chunks]);

    /// <summary>Creates a reverse-video MMR mask that selects the complete image.</summary>
    /// <param name="size">The JPEG and page dimensions.</param>
    /// <returns>The complete Smmr chunk.</returns>
    internal static byte[] CreateSolidMask(ImageSize size)
    {
        const int HeaderLength = 8;
        const int FlagOffset = 3;
        const int WidthOffset = 4;
        const int HeightOffset = 6;
        const int BitsPerByte = 8;
        var payload = new byte[HeaderLength + ((size.Height + BitsPerByte - 1) / BitsPerByte)];
        "MMR"u8.CopyTo(payload);
        payload[FlagOffset] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(WidthOffset), (ushort)size.Width);
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(HeightOffset), (ushort)size.Height);

        // Every row is white, coded as a single V(0) bit against the previous white row.
        payload.AsSpan(HeaderLength).Fill(byte.MaxValue);
        return CreateChunk("Smmr"u8, payload);
    }

    /// <summary>Creates an IFF form from padded child chunks.</summary>
    /// <param name="type">The four-byte form type.</param>
    /// <param name="chunks">The chunks in serialized order.</param>
    /// <returns>The complete form.</returns>
    internal static byte[] CreateForm(ReadOnlySpan<byte> type, params byte[][] chunks)
    {
        var payload = new byte[sizeof(uint) + chunks.Sum(static chunk => chunk.Length)];
        type.CopyTo(payload);
        var offset = sizeof(uint);
        foreach (var chunk in chunks)
        {
            chunk.CopyTo(payload.AsSpan(offset));
            offset += chunk.Length;
        }

        return CreateChunk("FORM"u8, payload);
    }

    /// <summary>Prefixes a form with the DjVu file signature.</summary>
    /// <param name="form">The complete outer form.</param>
    /// <returns>The DjVu document.</returns>
    internal static byte[] Wrap(byte[] form) => [.. "AT&T"u8, .. form];

    /// <summary>Writes an IFF chunk and includes its alignment byte when needed.</summary>
    /// <param name="type">The four-byte chunk identifier.</param>
    /// <param name="payload">The chunk data without padding.</param>
    /// <returns>The aligned chunk.</returns>
    internal static byte[] CreateChunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        var chunk = new byte[ChunkHeaderLength + payload.Length + (payload.Length & 1)];
        type.CopyTo(chunk);
        BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(sizeof(uint)), payload.Length);
        payload.CopyTo(chunk.AsSpan(ChunkHeaderLength));
        return chunk;
    }
}
