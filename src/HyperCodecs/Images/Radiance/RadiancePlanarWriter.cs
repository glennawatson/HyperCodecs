// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Radiance;

/// <summary>Writes the four adaptive run-length component planes of one RGBE scanline.</summary>
internal static class RadiancePlanarWriter
{
    /// <summary>The number of component planes and the size of the row marker.</summary>
    private const int Components = sizeof(uint);

    /// <summary>The first and second bytes of a planar row marker.</summary>
    private const byte Marker = 2;

    /// <summary>The base count code for a repeated value.</summary>
    private const int RunBias = 128;

    /// <summary>The largest count for a literal or repeated packet.</summary>
    private const int MaximumPacket = RunBias - 1;

    /// <summary>The minimum number of identical bytes written as a run.</summary>
    private const int MinimumRun = 4;

    /// <summary>Writes the row marker and all four planes using caller-owned scratch space.</summary>
    /// <param name="row">The interleaved RGBE samples.</param>
    /// <param name="plane">Scratch space for one component of every pixel.</param>
    /// <param name="destination">The writer receiving the scanline.</param>
    /// <param name="cancellationToken">Cancels packet writing.</param>
    internal static void Write(ReadOnlySpan<byte> row, Span<byte> plane, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var marker = destination.GetSpan(Components)[..Components];
        marker[0] = Marker;
        marker[1] = Marker;
        BinaryPrimitives.WriteUInt16BigEndian(marker[sizeof(ushort)..], (ushort)plane.Length);
        destination.Advance(Components);

        for (var component = 0; component < Components; component++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var pixel = 0; pixel < plane.Length; pixel++)
            {
                plane[pixel] = row[(pixel * Components) + component];
            }

            WritePackets(plane, destination, cancellationToken);
        }
    }

    /// <summary>Writes literal groups separated by repeated values.</summary>
    /// <param name="values">One component of each scanline pixel.</param>
    /// <param name="destination">The writer receiving the packets.</param>
    /// <param name="cancellationToken">Cancels packet writing.</param>
    private static void WritePackets(ReadOnlySpan<byte> values, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!values.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var limit = Math.Min(values.Length, MaximumPacket);
            if (StartsRun(values))
            {
                var end = values[..limit].IndexOfAnyExcept(values[0]);
                var count = end < 0 ? limit : end;
                var packet = destination.GetSpan(sizeof(ushort));
                packet[0] = (byte)(RunBias + count);
                packet[1] = values[0];
                destination.Advance(sizeof(ushort));
                values = values[count..];
            }
            else
            {
                var count = LiteralLength(values, limit);
                var packet = destination.GetSpan(count + 1);
                packet[0] = (byte)count;
                values[..count].CopyTo(packet[1..]);
                destination.Advance(count + 1);
                values = values[count..];
            }
        }
    }

    /// <summary>Finds the end of a nonempty literal packet.</summary>
    /// <param name="values">The remaining component values.</param>
    /// <param name="limit">The largest packet that can be written.</param>
    /// <returns>The number of literal values before the next useful run or the packet limit.</returns>
    private static int LiteralLength(ReadOnlySpan<byte> values, int limit)
    {
        var count = 1;
        while (count < limit && !StartsRun(values[count..]))
        {
            count++;
        }

        return count;
    }

    /// <summary>Checks whether at least four consecutive values match.</summary>
    /// <param name="values">The remaining component values.</param>
    /// <returns>Whether the next values can be written as a run.</returns>
    private static bool StartsRun(ReadOnlySpan<byte> values) =>
        values.Length >= MinimumRun && values[..MinimumRun].IndexOfAnyExcept(values[0]) < 0;
}
