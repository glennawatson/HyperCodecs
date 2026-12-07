// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Generates a mono Floor 0 track with two-dimensional books and known residue vectors.</summary>
internal static class VorbisFloorZeroInput
{
    /// <summary>The smaller odd order, using three codewords.</summary>
    internal const int ShortOdd = 5;

    /// <summary>The smaller even order, using three codewords.</summary>
    internal const int ShortEven = 6;

    /// <summary>The larger odd order, using eight codewords.</summary>
    internal const int LongOdd = 15;

    /// <summary>The larger even order, using eight codewords.</summary>
    internal const int LongEven = 16;

    /// <summary>The sample rate of the synthetic stream.</summary>
    private const int SampleRate = 22_050;

    /// <summary>The octet holding the low seven bits of the order above one preceding bit.</summary>
    private const int OrderOffset = 65;

    /// <summary>The first octet of the LSP vector multiplicands.</summary>
    private const int MultiplicandsOffset = 26;

    /// <summary>The threshold for choosing vectors with wider angular separation.</summary>
    private const int ShortOrder = 8;

    /// <summary>Gets the identification header for 256-sample short and long blocks.</summary>
    internal static ReadOnlySpan<byte> Identification =>
    [
        0x01, 0x76, 0x6F, 0x72, 0x62, 0x69, 0x73, 0x00, 0x00, 0x00, 0x00, 0x01,
        0x22, 0x56, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x88, 0x01,
    ];

    /// <summary>Gets the setup packet for an order-15 Floor 0 and one type-1 residue.</summary>
    internal static ReadOnlySpan<byte> Setup =>
    [
        0x05, 0x76, 0x6F, 0x72, 0x62, 0x69, 0x73, 0x02, 0x42, 0x43, 0x56, 0x02,
        0x00, 0x02, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00,
        0x00, 0x62, 0x64, 0x98, 0x61, 0x84, 0x86, 0xAC, 0x02, 0x00, 0x02, 0x00,
        0x00, 0x00, 0x20, 0x34, 0x64, 0x25, 0x00, 0x20, 0x00, 0x00, 0x00, 0x00,
        0x02, 0x00, 0x00, 0x00, 0x10, 0x00, 0x00, 0x20, 0x46, 0x42, 0x08, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x1E, 0x44, 0xAC, 0x42, 0x00, 0x0C, 0x18,
        0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x1E, 0x00,
        0x00, 0x80, 0x80, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x10,
    ];

    /// <summary>Creates the track configuration consumed by the public audio decoder factory.</summary>
    /// <param name="order">An order of 5, 6, 15, or 16.</param>
    /// <returns>The synthetic mono Vorbis track.</returns>
    internal static MediaTrack CreateTrack(int order)
    {
        var first = Identification;
        var setup = Setup;
        var configuration = new byte[sizeof(int) + first.Length + sizeof(int) + setup.Length];
        BinaryPrimitives.WriteInt32LittleEndian(configuration, first.Length);
        first.CopyTo(configuration.AsSpan(sizeof(int)));
        var rest = configuration.AsSpan(sizeof(int) + first.Length);
        BinaryPrimitives.WriteInt32LittleEndian(rest, setup.Length);
        var header = rest[sizeof(int)..];
        setup.CopyTo(header);
        header[OrderOffset] = (byte)(order << 1);
        if (order < ShortOrder)
        {
            ReadOnlySpan<byte> multiplicands = [0x04, 0x41, 0x04, 0x85];
            multiplicands.CopyTo(header[MultiplicandsOffset..]);
        }

        return new(0, MediaTrackKind.Audio, MediaCodec.Vorbis, SampleRate, 1, 0, 0, 0, configuration);
    }

    /// <summary>Creates a packet with nonzero amplitudes and alternating residue vectors.</summary>
    /// <param name="order">The track's order of 5, 6, 15, or 16.</param>
    /// <param name="alternate">Whether to use the second amplitude and vector sequence.</param>
    /// <returns>The audio packet.</returns>
    internal static MediaPacket CreatePacket(int order, bool alternate)
    {
        var data = alternate ? AlternatePacket(order) : FirstPacket(order);
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        return packet;
    }

    /// <summary>Gets the first coded floor and residue for the overlap test.</summary>
    /// <param name="order">The floor's angle count.</param>
    /// <returns>The packet bytes.</returns>
    private static ReadOnlySpan<byte> FirstPacket(int order) => order < ShortOrder
        ? [0x10, 0xA0, 0xAA, 0x8A, 0xAA, 0x2A, 0xAA, 0xAA, 0xA8, 0xAA, 0x02]
        : [0x10, 0x00, 0x54, 0x55, 0x51, 0x55, 0x45, 0x55, 0x15, 0x55, 0x55];

    /// <summary>Gets a second amplitude and changes the residue in the neighboring block.</summary>
    /// <param name="order">The floor's angle count.</param>
    /// <returns>The packet bytes.</returns>
    private static ReadOnlySpan<byte> AlternatePacket(int order) => order < ShortOrder
        ? [0x12, 0x57, 0x45, 0x55, 0x15, 0x55, 0x55, 0x54, 0x55, 0x51, 0x05]
        : [0x12, 0xFF, 0xAA, 0xA8, 0xAA, 0xA2, 0xAA, 0x8A, 0xAA, 0x2A, 0xAA];
}
