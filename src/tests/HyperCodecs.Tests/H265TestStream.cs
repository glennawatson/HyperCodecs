// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Reads the packets of an H.265 fixture and makes packets for the decoder.</summary>
internal static class H265TestStream
{
    /// <summary>The time between packets, in seconds.</summary>
    internal const double Step = 0.04;

    /// <summary>The bytes of the length in front of each unit of a packet.</summary>
    private const int LengthBytes = 4;

    /// <summary>The bytes of a configuration record before its arrays.</summary>
    private const int RecordHeaderBytes = 23;

    /// <summary>The position of the length size.</summary>
    private const int LengthSizeAt = 21;

    /// <summary>The position of the number of arrays.</summary>
    private const int ArrayCountAt = 22;

    /// <summary>The NAL unit type of a sequence parameter set.</summary>
    private const int SequenceType = 33;

    /// <summary>The NAL unit type of a picture parameter set.</summary>
    private const int PictureType = 34;

    /// <summary>The largest byte that must be escaped after two zeros.</summary>
    private const byte EscapeLimit = 3;

    /// <summary>The zeros in a row that make the next small byte need escaping.</summary>
    private const int EscapeZeros = 2;

    /// <summary>The emulation prevention byte.</summary>
    private const byte EscapeByte = 3;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits to shift a NAL unit type into its header.</summary>
    private const int TypeShift = 1;

    /// <summary>The number of arrays of a configuration record: one of each kind of parameter set.</summary>
    private const int ArrayCount = 2;

    /// <summary>Opens a fixture and reads its packets.</summary>
    /// <param name="name">The fixture name.</param>
    /// <returns>The track and the packets.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    internal static (MediaTrack Track, List<byte[]> Packets) Load(string name)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.mp4")) ?? throw new InvalidDataException(name);
        var index = container.FindTrack(MediaTrackKind.Video);
        var packets = new List<byte[]>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == index)
            {
                packets.Add(packet.Data.ToArray());
            }
        }

        return (container.Tracks[index], packets);
    }

    /// <summary>Makes a NAL unit of the base layer: its header and the payload with emulation prevention bytes added.</summary>
    /// <param name="type">The NAL unit type.</param>
    /// <param name="payload">The payload.</param>
    /// <returns>The NAL unit.</returns>
    internal static byte[] Unit(int type, byte[] payload)
    {
        var unit = new List<byte> { (byte)(type << TypeShift), 1 };
        var zeros = 0;
        foreach (var value in payload)
        {
            if (zeros >= EscapeZeros && value <= EscapeLimit)
            {
                unit.Add(EscapeByte);
                zeros = 0;
            }

            unit.Add(value);
            zeros = value == 0 ? zeros + 1 : 0;
        }

        return [.. unit];
    }

    /// <summary>Makes a packet of length-prefixed NAL units, with four bytes of length.</summary>
    /// <param name="units">The NAL units.</param>
    /// <returns>The packet.</returns>
    internal static byte[] Packet(params byte[][] units)
    {
        var packet = new List<byte>();
        foreach (var unit in units)
        {
            var length = new byte[LengthBytes];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, unit.Length);
            packet.AddRange(length);
            packet.AddRange(unit);
        }

        return [.. packet];
    }

    /// <summary>Makes a decoder configuration record that holds one sequence parameter set and one picture parameter set.</summary>
    /// <param name="sequence">The sequence parameter set payload.</param>
    /// <param name="picture">The picture parameter set payload.</param>
    /// <returns>The track.</returns>
    internal static MediaTrack Track(byte[] sequence, byte[] picture)
    {
        var record = new List<byte>(new byte[RecordHeaderBytes]);
        record[LengthSizeAt] = LengthBytes - 1;
        record[ArrayCountAt] = ArrayCount;
        foreach (var (type, payload) in new[] { (SequenceType, sequence), (PictureType, picture) })
        {
            var unit = Unit(type, payload);
            record.AddRange([(byte)type, 0, 1, (byte)(unit.Length >> ByteBits), (byte)unit.Length]);
            record.AddRange(unit);
        }

        return new(0, MediaTrackKind.Video, MediaCodec.H265, 0, 0, 0, 0, 0, record.ToArray());
    }

    /// <summary>Makes a packet.</summary>
    /// <param name="data">The packet's bytes.</param>
    /// <param name="time">The time in seconds.</param>
    /// <returns>The packet.</returns>
    internal static MediaPacket MakePacket(byte[] data, double time)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, time, Step, true));
        return packet;
    }
}
