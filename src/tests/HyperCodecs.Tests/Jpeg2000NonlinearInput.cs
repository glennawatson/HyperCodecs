// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Inserts independently authored Annex K marker segments into a Part 1 fixture.</summary>
internal static class Jpeg2000NonlinearInput
{
    /// <summary>Gets an unsigned eight-bit square-root curve with no toe segment.</summary>
    internal static ReadOnlySpan<byte> SquareRoot => [0xFF, 0xFF, 0x07, 0x01,
        0x02, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00];

    /// <summary>Gets a full-domain descending lookup table with signed 16-bit output.</summary>
    internal static ReadOnlySpan<byte> Invert => [0xFF, 0xFF, 0x8F, 0x02, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x10, 0xFF, 0xFF, 0x00, 0x00];

    /// <summary>Gets a 32-bit lookup table with unsigned 38-bit output.</summary>
    internal static ReadOnlySpan<byte> Wide => [0xFF, 0xFF, 0x25, 0x02, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x20, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>Gets the byte-range lookup table with a single peak and symmetric slopes.</summary>
    internal static ReadOnlySpan<byte> Triangle =>
        [0xFF, 0xFF, 0x07, 0x02, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x08, 0x00, 0xFF, 0x00];

    /// <summary>Encodes the supplied unsigned gray samples without a transform.</summary>
    /// <param name="pixels">The samples before applying the test marker.</param>
    /// <param name="size">The native image dimensions.</param>
    /// <param name="options">The wavelet and tiling options.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The complete Part 1 codestream.</returns>
    internal static byte[] EncodeGray(ReadOnlySpan<byte> pixels, ImageSize size, in Jpeg2000EncodingOptions options, CancellationToken token)
    {
        var raw = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(pixels, new(size, 1, Jpeg2000SamplePrecision.ByteBits), options, raw, token);
        return raw.WrittenSpan.ToArray();
    }

    /// <summary>Inserts an NLT marker immediately after SIZ and advertises the capability in Rsiz.</summary>
    /// <param name="raw">The original Part 1 codestream.</param>
    /// <param name="payload">The marker body.</param>
    /// <returns>A Part 2 codestream with the same compressed packets.</returns>
    internal static byte[] WithMain(ReadOnlySpan<byte> raw, ReadOnlySpan<byte> payload)
    {
        const ushort NonlinearPartTwo = 0x8200;
        const int SizeLength = sizeof(ushort) * 2;
        var next = SizeLength + BinaryPrimitives.ReadUInt16BigEndian(raw[SizeLength..]);
        var result = Insert(raw, payload, next);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(SizeLength + sizeof(ushort)), NonlinearPartTwo);
        return result;
    }

    /// <summary>Inserts an NLT at the start of the requested tile and corrects its length.</summary>
    /// <param name="raw">The fixture with the Part 2 capability already signalled.</param>
    /// <param name="payload">The marker body.</param>
    /// <param name="tile">The zero-based position of the tile in the fixture.</param>
    /// <returns>The codestream with a tile-level override.</returns>
    internal static byte[] WithTile(ReadOnlySpan<byte> raw, ReadOnlySpan<byte> payload, int tile)
    {
        const int SizeLength = sizeof(ushort) * 2;
        const int TileLengthOffset = sizeof(ushort) * 3;
        const int TileStartBytes = TileLengthOffset + sizeof(uint) + sizeof(ushort);
        const ushort StartTile = 0xFF90;
        var cursor = SizeLength + BinaryPrimitives.ReadUInt16BigEndian(raw[SizeLength..]);
        while (BinaryPrimitives.ReadUInt16BigEndian(raw[cursor..]) != StartTile)
        {
            cursor += sizeof(ushort);
            cursor += BinaryPrimitives.ReadUInt16BigEndian(raw[cursor..]);
        }

        for (var index = 0; index < tile; index++)
        {
            cursor += (int)BinaryPrimitives.ReadUInt32BigEndian(raw[(cursor + TileLengthOffset)..]);
        }

        var length = cursor + TileLengthOffset;
        var result = Insert(raw, payload, cursor + TileStartBytes);
        var originalLength = BinaryPrimitives.ReadUInt32BigEndian(raw[length..]);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(length), originalLength + (uint)(result.Length - raw.Length));
        return result;
    }

    /// <summary>Copies the fixture around one complete NLT segment.</summary>
    /// <param name="raw">The original codestream.</param>
    /// <param name="payload">The marker body.</param>
    /// <param name="offset">The marker insertion point.</param>
    /// <returns>The result with the new marker framing.</returns>
    private static byte[] Insert(ReadOnlySpan<byte> raw, ReadOnlySpan<byte> payload, int offset)
    {
        const ushort Nonlinearity = 0xFF76;
        const int MarkerBytes = sizeof(ushort) * 2;
        var result = new byte[raw.Length + MarkerBytes + payload.Length];
        raw[..offset].CopyTo(result);
        var marker = result.AsSpan(offset);
        BinaryPrimitives.WriteUInt16BigEndian(marker, Nonlinearity);
        BinaryPrimitives.WriteUInt16BigEndian(marker[sizeof(ushort)..], (ushort)(sizeof(ushort) + payload.Length));
        payload.CopyTo(marker[MarkerBytes..]);
        raw[offset..].CopyTo(marker[(MarkerBytes + payload.Length)..]);
        return result;
    }
}
