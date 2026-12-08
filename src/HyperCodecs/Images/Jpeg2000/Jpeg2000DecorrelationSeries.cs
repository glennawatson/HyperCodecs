// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Locates an MCT or MCC definition and joins only selected fragmented definitions.</summary>
internal static class Jpeg2000DecorrelationSeries
{
    /// <summary>The ten low-order Imct bits identifying the array index and kind.</summary>
    internal const int ArrayKeyMask = 0x3FF;

    /// <summary>Reads the tile definition when present, otherwise the main-header definition.</summary>
    /// <param name="main">The validated main header marker span.</param>
    /// <param name="tile">The validated first tile-part header marker span.</param>
    /// <param name="marker">The marker code of the series.</param>
    /// <param name="key">The collection index or array index and kind.</param>
    /// <param name="scratch">Storage used only when the definition spans multiple segments.</param>
    /// <param name="format">The selected series' exact marker identifier.</param>
    /// <param name="token">Cancels reading series fragments.</param>
    /// <returns>The complete parameters without the sequence fields.</returns>
    /// <exception cref="InvalidDataException">The referenced definition is missing.</exception>
    internal static ReadOnlySpan<byte> Read(
        ReadOnlySpan<byte> main,
        ReadOnlySpan<byte> tile,
        ushort marker,
        int key,
        ref Jpeg2000LayerBuffer<byte> scratch,
        out int format,
        CancellationToken token)
    {
        scratch.Reset();
        var series = Find(tile, marker, key, ref scratch, out format, token);
        if (format < 0)
        {
            series = Find(main, marker, key, ref scratch, out format, token);
        }

        return !series.IsEmpty ? series : throw new InvalidDataException("A JPEG 2000 component transform references an absent marker series.");
    }

    /// <summary>Validates the fragment order and removes its sequence fields.</summary>
    /// <param name="payload">The marker payload.</param>
    /// <param name="marker">The array or collection marker code.</param>
    /// <param name="sequence">The next expected fragment number.</param>
    /// <param name="identifier">The current exact series identifier.</param>
    /// <param name="format">The series identifier from the first fragment.</param>
    /// <param name="finalIndex">The last fragment number from the first fragment.</param>
    /// <returns>The parameter bytes supplied by this fragment.</returns>
    /// <exception cref="InvalidDataException">The fragments are inconsistent or out of order.</exception>
    internal static ReadOnlySpan<byte> ReadFragment(ReadOnlySpan<byte> payload, ushort marker, int sequence, int identifier, scoped ref int format, scoped ref int finalIndex)
    {
        if (BinaryPrimitives.ReadUInt16BigEndian(payload) != sequence || (sequence != 0 && (sequence > finalIndex || identifier != format)))
        {
            throw new InvalidDataException("Invalid JPEG 2000 component transform marker order.");
        }

        var prefix = sizeof(ushort) + (marker == Jpeg2000DecorrelationMarkers.Array ? sizeof(ushort) : sizeof(byte));
        if (sequence != 0)
        {
            return payload[prefix..];
        }

        if (payload.Length < prefix + sizeof(ushort))
        {
            throw new InvalidDataException("Truncated JPEG 2000 component transform series length.");
        }

        finalIndex = BinaryPrimitives.ReadUInt16BigEndian(payload[prefix..]);
        format = identifier;
        return payload[(prefix + sizeof(ushort))..];
    }

    /// <summary>Reads one complete marker series from a bounded header.</summary>
    /// <param name="header">The marker bytes before SOT or SOD.</param>
    /// <param name="marker">The marker code of the requested series.</param>
    /// <param name="key">The collection or array identifier.</param>
    /// <param name="scratch">Storage for joining the series fragments.</param>
    /// <param name="format">The exact identifier, including array precision.</param>
    /// <param name="token">Cancels scanning the header.</param>
    /// <returns>The body, or empty when the key is absent.</returns>
    /// <exception cref="InvalidDataException">The referenced series is malformed, incomplete or repeated.</exception>
    private static ReadOnlySpan<byte> Find(
        ReadOnlySpan<byte> header,
        ushort marker,
        int key,
        ref Jpeg2000LayerBuffer<byte> scratch,
        out int format,
        CancellationToken token)
    {
        var cursor = 0;
        var sequence = 0;
        var finalIndex = -1;
        ReadOnlySpan<byte> single = default;
        format = -1;
        while (cursor < header.Length)
        {
            var code = Jpeg2000Header.ReadHeaderMarker(header, ref cursor, token);
            var payload = Jpeg2000Header.ReadSegment(header, ref cursor);
            if (code != marker || !Matches(payload, marker, key, out var identifier))
            {
                continue;
            }

            var fragment = ReadFragment(payload, marker, sequence, identifier, ref format, ref finalIndex);
            if (finalIndex == 0)
            {
                single = fragment;
            }
            else
            {
                scratch.AppendRange(fragment);
            }

            sequence++;
        }

        if (sequence != finalIndex + 1)
        {
            throw new InvalidDataException("Incomplete JPEG 2000 component transform marker series.");
        }

        return finalIndex > 0 ? scratch.Items : single;
    }

    /// <summary>Checks a marker's series identifier, ignoring the array element precision in the key.</summary>
    /// <param name="payload">The marker payload.</param>
    /// <param name="marker">The array or collection marker code.</param>
    /// <param name="key">The expected identifier after masking the format bits.</param>
    /// <param name="identifier">Receives the full identifier.</param>
    /// <returns>Whether this is a fragment of the referenced definition.</returns>
    /// <exception cref="InvalidDataException">The marker identifier is truncated.</exception>
    private static bool Matches(ReadOnlySpan<byte> payload, ushort marker, int key, out int identifier)
    {
        var identifierBytes = marker == Jpeg2000DecorrelationMarkers.Array ? sizeof(ushort) : sizeof(byte);
        if (payload.Length < sizeof(ushort) + identifierBytes)
        {
            throw new InvalidDataException("Truncated JPEG 2000 component transform identifier.");
        }

        identifier = identifierBytes == sizeof(byte) ? payload[sizeof(ushort)] : BinaryPrimitives.ReadUInt16BigEndian(payload[sizeof(ushort)..]);
        return (identifier & ArrayKeyMask) == key;
    }
}
