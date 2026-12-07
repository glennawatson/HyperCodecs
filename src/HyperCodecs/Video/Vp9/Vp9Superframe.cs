// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>Bounds the individual coded frames using the optional VP9 Annex B trailer index.</summary>
internal static class Vp9Superframe
{
    /// <summary>The maximum number of frames indexed by one packet.</summary>
    internal const int MaximumFrames = 8;

    /// <summary>The mask selecting the three-bit index marker.</summary>
    private const byte MarkerMask = 0xE0;

    /// <summary>The three-bit marker at both ends of the index.</summary>
    private const byte MarkerValue = 0xC0;

    /// <summary>The mask selecting the stored frame count minus one.</summary>
    private const int CountMask = MaximumFrames - 1;

    /// <summary>The offset of the frame size field width minus one.</summary>
    private const int SizeShift = 3;

    /// <summary>The mask selecting the frame size field width.</summary>
    private const int SizeMask = 3;

    /// <summary>Bits in an index size byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The leading and trailing markers together.</summary>
    private const int MarkerBytes = 2;

    /// <summary>Produces the validated payload size of each frame in packet order.</summary>
    /// <param name="packet">One raw frame or an indexed superframe.</param>
    /// <param name="lengths">Space for up to eight frame lengths.</param>
    /// <returns>The number of frames.</returns>
    /// <exception cref="InvalidDataException">The packet or its index is incomplete.</exception>
    internal static int Read(ReadOnlySpan<byte> packet, Span<int> lengths)
    {
        if (packet.IsEmpty)
        {
            throw new InvalidDataException("The VP9 packet is empty.");
        }

        var marker = packet[^1];
        if ((marker & MarkerMask) != MarkerValue)
        {
            lengths[0] = packet.Length;
            return 1;
        }

        var count = (marker & CountMask) + 1;
        var width = ((marker >> SizeShift) & SizeMask) + 1;
        var payload = packet.Length - MarkerBytes - (count * width);
        if (payload < 1 || packet[payload] != marker)
        {
            throw new InvalidDataException("The VP9 superframe index is incomplete.");
        }

        ReadLengths(packet[(payload + 1)..^1], payload, width, lengths[..count]);
        return count;
    }

    /// <summary>Checks each indexed size against the remaining payload.</summary>
    /// <param name="index">The little-endian size fields.</param>
    /// <param name="remaining">Bytes before the index.</param>
    /// <param name="width">Bytes per size field.</param>
    /// <param name="lengths">Space for the validated sizes.</param>
    /// <exception cref="InvalidDataException">The frame sizes do not match the payload length.</exception>
    private static void ReadLengths(ReadOnlySpan<byte> index, int remaining, int width, Span<int> lengths)
    {
        for (var frame = 0; frame < lengths.Length; frame++)
        {
            uint length = 0;
            for (var octet = 0; octet < width; octet++)
            {
                length |= (uint)index[(frame * width) + octet] << (octet * ByteBits);
            }

            if (length == 0 || length > (uint)remaining)
            {
                throw new InvalidDataException("A VP9 superframe index entry exceeds its payload.");
            }

            lengths[frame] = (int)length;
            remaining -= (int)length;
        }

        if (remaining != 0)
        {
            throw new InvalidDataException("The VP9 superframe sizes do not cover the payload.");
        }
    }
}
