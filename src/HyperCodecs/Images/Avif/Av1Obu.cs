// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Reads low-overhead AV1 OBU framing in the ISO media binding.</summary>
internal static class Av1Obu
{
    /// <summary>The sequence header OBU type.</summary>
    internal const int SequenceHeader = 1;

    /// <summary>The OBU type holding both the frame header and tile data.</summary>
    internal const int Frame = 6;

    /// <summary>The display-independent metadata OBU type.</summary>
    internal const int Metadata = 5;

    /// <summary>The temporal delimiter OBU type.</summary>
    internal const int TemporalDelimiter = 2;

    /// <summary>The padding OBU type.</summary>
    internal const int Padding = 15;

    /// <summary>The OBU forbidden and reserved bits.</summary>
    private const int InvalidHeaderMask = 0b1000_0001;

    /// <summary>The mask extracting the four type bits.</summary>
    private const int TypeMask = 0b0111_1000;

    /// <summary>The right shift to recover the OBU type.</summary>
    private const int TypeShift = 3;

    /// <summary>The presence bit for an OBU extension header.</summary>
    private const int ExtensionFlag = 0b0000_0100;

    /// <summary>The presence bit for the payload length.</summary>
    private const int LengthFlag = 0b0000_0010;

    /// <summary>The continuation bit in an unsigned LEB128 number.</summary>
    private const int LebContinuation = 0x80;

    /// <summary>The number of payload bits in each LEB128 byte.</summary>
    private const int LebChunkBits = 7;

    /// <summary>The maximum count of bytes in an AV1 LEB128 field.</summary>
    private const int MaxLebBytes = 8;

    /// <summary>Consumes one bounded OBU and exposes its payload without copying it.</summary>
    /// <param name="item">The unread AV1 item bytes.</param>
    /// <param name="type">Receives the OBU type.</param>
    /// <param name="consumed">Receives the entire size of the OBU, including its header.</param>
    /// <returns>The OBU payload.</returns>
    /// <exception cref="InvalidDataException">The header or payload length is invalid.</exception>
    /// <exception cref="NotSupportedException">The OBU uses extension headers.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> Read(ReadOnlySpan<byte> item, out int type, out int consumed) =>
        ReadCore(item, out type, out consumed, allowBaseLayerExtension: false);

    /// <summary>Consumes a low-overhead OBU, including an extension for the base layer.</summary>
    /// <param name="item">Unread bytes in the current temporal unit.</param>
    /// <param name="type">Receives the OBU type.</param>
    /// <param name="consumed">Receives the entire size, including the header.</param>
    /// <returns>The bounded OBU payload.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> ReadVideo(ReadOnlySpan<byte> item, out int type, out int consumed) =>
        ReadCore(item, out type, out consumed, allowBaseLayerExtension: true);

    /// <summary>Reads an OBU header and bounds the associated payload.</summary>
    /// <param name="item">Unread bytes in the containing unit.</param>
    /// <param name="type">Receives the OBU type.</param>
    /// <param name="consumed">Receives the size including the header.</param>
    /// <param name="allowBaseLayerExtension">True to accept an extension with temporal and spatial ID zero.</param>
    /// <returns>The bounded OBU payload.</returns>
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
        var count = Math.Min(item.Length, MaxLebBytes);
        ulong length = 0;
        for (var index = 0; index < count; index++)
        {
            var current = item[index];
            length |= (ulong)(current & (LebContinuation - 1)) << (index * LebChunkBits);
            if ((current & LebContinuation) != 0)
            {
                continue;
            }

            item = item[(index + 1)..];
            return length <= int.MaxValue ? (int)length : throw new InvalidDataException("AV1 OBU length cannot fit in its item.");
        }

        throw new InvalidDataException("Invalid AV1 OBU length.");
    }
}
