// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Reads low-overhead AV1 open bitstream unit framing in the ISO media binding.</summary>
internal static class Av1OpenBitstreamUnit
{
    /// <summary>The sequence header open bitstream unit type.</summary>
    internal const int SequenceHeader = 1;

    /// <summary>The open bitstream unit type holding both the frame header and tile data.</summary>
    internal const int Frame = 6;

    /// <summary>The display-independent metadata open bitstream unit type.</summary>
    internal const int Metadata = 5;

    /// <summary>The temporal delimiter open bitstream unit type.</summary>
    internal const int TemporalDelimiter = 2;

    /// <summary>The padding open bitstream unit type.</summary>
    internal const int Padding = 15;

    /// <summary>The open bitstream unit forbidden and reserved bits.</summary>
    private const int InvalidHeaderMask = 0b1000_0001;

    /// <summary>The mask extracting the four type bits.</summary>
    private const int TypeMask = 0b0111_1000;

    /// <summary>The right shift to recover the open bitstream unit type.</summary>
    private const int TypeShift = 3;

    /// <summary>The presence bit for an open bitstream unit extension header.</summary>
    private const int ExtensionFlag = 0b0000_0100;

    /// <summary>The presence bit for the payload length.</summary>
    private const int LengthFlag = 0b0000_0010;

    /// <summary>The continuation bit in an unsigned LEB128 number.</summary>
    private const int Leb128Continuation = 0x80;

    /// <summary>The number of payload bits in each LEB128 byte.</summary>
    private const int Leb128ChunkBits = 7;

    /// <summary>The maximum count of bytes in an AV1 LEB128 field.</summary>
    private const int MaximumLeb128Bytes = 8;

    /// <summary>Consumes one bounded open bitstream unit and exposes its payload without copying it.</summary>
    /// <param name="item">The unread AV1 item bytes.</param>
    /// <param name="type">Receives the open bitstream unit type.</param>
    /// <param name="consumed">Receives the entire size of the open bitstream unit, including its header.</param>
    /// <returns>The open bitstream unit payload.</returns>
    /// <exception cref="InvalidDataException">The header or payload length is invalid.</exception>
    /// <exception cref="NotSupportedException">The open bitstream unit uses extension headers.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> Read(ReadOnlySpan<byte> item, out int type, out int consumed) =>
        ReadCore(item, out type, out consumed, allowBaseLayerExtension: false);

    /// <summary>Consumes a low-overhead open bitstream unit, including an extension for the base layer.</summary>
    /// <param name="item">Unread bytes in the current temporal unit.</param>
    /// <param name="type">Receives the open bitstream unit type.</param>
    /// <param name="consumed">Receives the entire size, including the header.</param>
    /// <returns>The bounded open bitstream unit payload.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> ReadVideo(ReadOnlySpan<byte> item, out int type, out int consumed) =>
        ReadCore(item, out type, out consumed, allowBaseLayerExtension: true);

    /// <summary>Reads an open bitstream unit header and bounds the associated payload.</summary>
    /// <param name="item">Unread bytes in the containing unit.</param>
    /// <param name="type">Receives the open bitstream unit type.</param>
    /// <param name="consumed">Receives the size including the header.</param>
    /// <param name="allowBaseLayerExtension">True to accept an extension with temporal and spatial identifier zero.</param>
    /// <returns>The bounded open bitstream unit payload.</returns>
    /// <exception cref="InvalidDataException">The header or payload length is invalid.</exception>
    /// <exception cref="NotSupportedException">The extension addresses an unavailable layer.</exception>
    private static ReadOnlySpan<byte> ReadCore(ReadOnlySpan<byte> item, out int type, out int consumed, bool allowBaseLayerExtension)
    {
        if (item.IsEmpty)
        {
            throw new InvalidDataException("AV1 OBU header is missing.");
        }

        var header = item[0];
        var payload = item[1..];
        if ((header & InvalidHeaderMask) != 0)
        {
            throw new InvalidDataException("Invalid AV1 OBU header.");
        }

        if ((header & ExtensionFlag) != 0)
        {
            payload = ReadExtension(payload, allowBaseLayerExtension);
        }

        type = (header & TypeMask) >> TypeShift;
        var length = (header & LengthFlag) == 0 ? payload.Length : ReadLength(ref payload);
        if (length > payload.Length)
        {
            throw new InvalidDataException("AV1 OBU payload crosses its item boundary.");
        }

        consumed = item.Length - payload.Length + length;
        return payload[..length];
    }

    /// <summary>Checks the optional temporal and spatial identifiers and reserved bits.</summary>
    /// <param name="payload">Bytes beginning at the extension header.</param>
    /// <param name="allowBaseLayerExtension">True to accept an extension for the base layer.</param>
    /// <returns>The bytes following the extension.</returns>
    /// <exception cref="InvalidDataException">The extension is missing or its reserved bits are set.</exception>
    /// <exception cref="NotSupportedException">The extension is unavailable in the supported operating mode.</exception>
    private static ReadOnlySpan<byte> ReadExtension(ReadOnlySpan<byte> payload, bool allowBaseLayerExtension)
    {
        const byte ReservedMask = 0b0000_0111;
        if (payload.IsEmpty || (payload[0] & ReservedMask) != 0)
        {
            throw new InvalidDataException("Invalid AV1 OBU extension header.");
        }

        if (!allowBaseLayerExtension || payload[0] != 0)
        {
            throw new NotSupportedException("AV1 OBU extension addresses an unsupported layer.");
        }

        return payload[1..];
    }

    /// <summary>Reads an AV1 LEB128 length without truncating an oversized result.</summary>
    /// <param name="item">The unread item bytes.</param>
    /// <returns>The bounded payload length.</returns>
    /// <exception cref="InvalidDataException">The length is truncated, unterminated or too large for the containing span.</exception>
    private static int ReadLength(ref ReadOnlySpan<byte> item)
    {
        var count = Math.Min(item.Length, MaximumLeb128Bytes);
        ulong length = 0;
        for (var index = 0; index < count; index++)
        {
            var current = item[index];
            length |= (ulong)(current & (Leb128Continuation - 1)) << (index * Leb128ChunkBits);
            if ((current & Leb128Continuation) != 0)
            {
                continue;
            }

            item = item[(index + 1)..];
            return length <= int.MaxValue ? (int)length : throw new InvalidDataException("AV1 OBU length cannot fit in its item.");
        }

        throw new InvalidDataException("Invalid AV1 OBU length.");
    }
}
