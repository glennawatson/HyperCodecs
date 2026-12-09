// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Changes the bytes of an FFV1 configuration or slice and writes the checksum again, so the decoder reads the changed values instead of refusing the checksum.</summary>
internal static class Ffv1TestSeal
{
    /// <summary>The bytes of a slice's 24 bit length.</summary>
    private const int LengthBytes = 3;

    /// <summary>The bytes of a slice footer: the length, the error status and the checksum.</summary>
    private const int Footer = LengthBytes + 1 + sizeof(uint);

    /// <summary>The shift of the highest byte of a length.</summary>
    private const int HighShift = 16;

    /// <summary>The shift of the middle byte of a length.</summary>
    private const int MiddleShift = 8;

    /// <summary>The bytes at the start of a slice, which hold its header.</summary>
    private const int HeaderBytes = 24;

    /// <summary>The share of changes that land in the header, as one in this many not landing there.</summary>
    private const int ElsewhereOneIn = 4;

    /// <summary>The most changes to one slice.</summary>
    private const int MostChanges = 3;

    /// <summary>The share of slices that are cut short, as one in this many.</summary>
    private const int CutOneIn = 6;

    /// <summary>Adds a checksum to the bytes of a configuration record.</summary>
    /// <param name="body">The record without its checksum.</param>
    /// <returns>The record with its checksum.</returns>
    internal static byte[] Configuration(byte[] body)
    {
        var sealedRecord = new byte[body.Length + sizeof(uint)];
        body.CopyTo(sealedRecord, 0);
        BinaryPrimitives.WriteUInt32BigEndian(sealedRecord.AsSpan(body.Length), Ffv1Parity.Append(body, 0));
        return sealedRecord;
    }

    /// <summary>Changes a configuration record and seals it again.</summary>
    /// <param name="record">The record with its checksum.</param>
    /// <param name="random">The source of the changes.</param>
    /// <returns>The changed record with a new checksum.</returns>
    internal static byte[] DamageConfiguration(byte[] record, SeededRandom random) =>
        Configuration(Change(record.AsSpan(0, record.Length - sizeof(uint)).ToArray(), random, record.Length));

    /// <summary>Changes the slices of a packet and seals each of them again.</summary>
    /// <param name="packet">The packet, whose slices all carry checksums.</param>
    /// <param name="random">The source of the changes.</param>
    /// <returns>The changed packet.</returns>
    internal static byte[] DamagePacket(byte[] packet, SeededRandom random)
    {
        List<byte[]> slices = [];
        var rest = packet.AsSpan();
        while (rest.Length > Footer)
        {
            var footer = rest[^Footer..];
            var length = (footer[0] << HighShift) | (footer[1] << MiddleShift) | footer[LengthBytes - 1];
            var offset = rest.Length - Footer - length;
            if (length == 0 || offset < 0)
            {
                break;
            }

            slices.Insert(0, Change(rest.Slice(offset, length).ToArray(), random, HeaderBytes));
            rest = rest[..offset];
        }

        return [.. slices.SelectMany(static slice => Slice(slice, 0))];
    }

    /// <summary>Splits a packet into its slices, each with its footer, in wire order.</summary>
    /// <param name="packet">The packet, whose slices all carry checksums.</param>
    /// <returns>The slices.</returns>
    internal static List<byte[]> Split(byte[] packet)
    {
        List<byte[]> slices = [];
        var rest = packet.AsSpan();
        while (rest.Length > Footer)
        {
            var footer = rest[^Footer..];
            var length = (footer[0] << HighShift) | (footer[1] << MiddleShift) | footer[LengthBytes - 1];
            var offset = rest.Length - Footer - length;
            slices.Insert(0, rest[offset..].ToArray());
            rest = rest[..offset];
        }

        return slices;
    }

    /// <summary>Writes a slice: its bytes, then its length, an error status of none and its checksum.</summary>
    /// <param name="payload">The bytes of the slice.</param>
    /// <returns>The slice with its footer.</returns>
    internal static byte[] Slice(byte[] payload) => Slice(payload, 0);

    /// <summary>Writes a slice: its bytes, then its length, an error status and its checksum.</summary>
    /// <param name="payload">The bytes of the slice.</param>
    /// <param name="status">The error status.</param>
    /// <returns>The slice with its footer.</returns>
    internal static byte[] Slice(byte[] payload, byte status)
    {
        var slice = new byte[payload.Length + Footer];
        payload.CopyTo(slice, 0);
        slice[payload.Length + LengthBytes] = status;
        slice[payload.Length] = (byte)(payload.Length >> HighShift);
        slice[payload.Length + 1] = (byte)(payload.Length >> MiddleShift);
        slice[payload.Length + LengthBytes - 1] = (byte)payload.Length;
        BinaryPrimitives.WriteUInt32BigEndian(slice.AsSpan(payload.Length + LengthBytes + 1), Ffv1Parity.Append(slice.AsSpan(0, payload.Length + LengthBytes + 1), 0));
        return slice;
    }

    /// <summary>Changes a few bytes, mostly near the start, and sometimes cuts the end off.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="random">The source of the changes.</param>
    /// <param name="near">How many bytes at the start take most of the changes.</param>
    /// <returns>The changed bytes, which are never empty.</returns>
    private static byte[] Change(byte[] data, SeededRandom random, int near)
    {
        var count = 1 + random.Next(MostChanges);
        for (var change = 0; change < count; change++)
        {
            var range = random.Next(ElsewhereOneIn) == 0 ? data.Length : Math.Min(near, data.Length);
            data[random.Next(range)] = (byte)random.Next(byte.MaxValue + 1);
        }

        return random.Next(CutOneIn) == 0 && data.Length > 1 ? data[..(1 + random.Next(data.Length - 1))] : data;
    }
}
