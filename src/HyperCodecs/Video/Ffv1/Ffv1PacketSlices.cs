// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Locates slice payloads by walking their RFC 9043 §4.9 footers backwards.</summary>
internal static class Ffv1PacketSlices
{
    /// <summary>The byte size of a slice's 24-bit payload length.</summary>
    private const int LengthBytes = 3;

    /// <summary>The full footer size when CRC parity is present.</summary>
    private const int ProtectedFooter = LengthBytes + 1 + sizeof(uint);

    /// <summary>The shift at the highest byte of a slice length.</summary>
    private const int HighByte = 16;

    /// <summary>The shift at the middle byte of a slice length.</summary>
    private const int MiddleByte = 8;

    /// <summary>Collects payloads in reverse wire order and verifies their protection before decoding.</summary>
    /// <param name="packet">The packet containing all slices.</param>
    /// <param name="configuration">The configured grid and error detection mode.</param>
    /// <param name="slices">Reusable storage for the payload locations.</param>
    /// <param name="cancellationToken">Cancels between slices.</param>
    /// <exception cref="InvalidDataException">A slice is missing, truncated or marked damaged.</exception>
    internal static void Read(ReadOnlySpan<byte> packet, Ffv1DecodingConfiguration configuration, List<Ffv1PacketSlicesPacketSlice> slices, CancellationToken cancellationToken)
    {
        slices.Clear();
        var footerBytes = configuration.SliceParity ? ProtectedFooter : LengthBytes;
        var maximum = configuration.Grid.Columns * configuration.Grid.Rows;
        while (!packet.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (packet.Length <= footerBytes || slices.Count == maximum)
            {
                throw new InvalidDataException("The FFV1 slice footer is missing or the packet has too many slices.");
            }

            var footer = packet[^footerBytes..];
            var length = (footer[0] << HighByte) | (footer[1] << MiddleByte) | footer[LengthBytes - 1];
            var offset = packet.Length - footerBytes - length;
            if (length == 0 || offset < 0)
            {
                throw new InvalidDataException("An FFV1 slice length is outside the packet.");
            }

            if (configuration.SliceParity)
            {
                ValidateParity(packet[offset..], footer[LengthBytes]);
            }

            slices.Add(new(offset, length));
            packet = packet[..offset];
        }

        if (slices.Count == 0)
        {
            throw new InvalidDataException("The FFV1 packet has no slices.");
        }
    }

    /// <summary>Checks the error status and remainder of a protected slice.</summary>
    /// <param name="slice">The slice including its footer.</param>
    /// <param name="errorStatus">The status reported by the encoder.</param>
    /// <exception cref="InvalidDataException">The slice has a nonzero error status or CRC remainder.</exception>
    private static void ValidateParity(ReadOnlySpan<byte> slice, byte errorStatus)
    {
        if (errorStatus != 0 || Ffv1Parity.Append(slice, 0) != 0)
        {
            throw new InvalidDataException("An FFV1 slice is marked damaged or its CRC does not match.");
        }
    }
}
