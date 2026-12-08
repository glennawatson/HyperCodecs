// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>Walks the data packets of an ASF file and gathers the media objects in them.</summary>
/// <remarks>The packets are found by walking them from the start, so a file whose indexes are missing or wrong plays; a damaged packet is skipped.</remarks>
internal static class AsfDataScanner
{
    /// <summary>Scans the data packets.</summary>
    /// <param name="window">The file.</param>
    /// <param name="range">Where the packets lie.</param>
    /// <param name="properties">The file properties, which give the packet sizes and the preroll.</param>
    /// <param name="streams">The streams by stream number.</param>
    /// <param name="cancellationToken">A token that stops the scan.</param>
    /// <returns>The media objects; the caller owns the arrays.</returns>
    internal static AsfScanResult Scan(FileWindow window, in AsfDataRange range, in AsfFileProperties properties, ReadOnlySpan<AsfStream> streams, CancellationToken cancellationToken)
    {
        Span<AsfOpenObject> open = stackalloc AsfOpenObject[AsfStream.Slots];
        var state = new AsfScanState(streams, open, properties.PrerollMilliseconds);
        try
        {
            var offset = range.Start;
            for (long number = 0; range.PacketCount == 0 || number < range.PacketCount; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var wanted = (int)Math.Min(properties.MaximumPacketSize, range.End - offset);
                if (wanted <= 0)
                {
                    break;
                }

                offset += ScanPacket(window, offset, wanted, properties, ref state);
            }

            return state.Finish();
        }
        catch
        {
            state.Return();
            throw;
        }
    }

    /// <summary>Reads one data packet.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The file offset of the packet.</param>
    /// <param name="wanted">The bytes of the packet, or the bytes left when the file ends first.</param>
    /// <param name="properties">The file properties.</param>
    /// <param name="state">Receives the media objects.</param>
    /// <returns>The bytes to the next packet.</returns>
    private static int ScanPacket(FileWindow window, long offset, int wanted, in AsfFileProperties properties, ref AsfScanState state)
    {
        var bytes = window.Get(offset, wanted);
        var packet = bytes[..Math.Min(bytes.Length, wanted)];
        var advance = properties.MaximumPacketSize;
        try
        {
            var header = AsfPacketHeader.Read(packet, properties.MaximumPacketSize);
            advance = Math.Max(header.PacketLength, properties.MinimumPacketSize);
            AsfPayloadReader.Read(packet, header, offset, ref state);
        }
        catch (InvalidDataException)
        {
            // A damaged packet keeps the payloads read before the damage; the next packet starts where the header said, or after a full-size packet.
        }

        return advance;
    }
}
