// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Tests how the slices of an FFV1 packet are found from their footers.</summary>
public sealed class Ffv1PacketSlicesTests
{
    /// <summary>The width and height of the picture the records describe.</summary>
    private const int Side = 64;

    /// <summary>The slices in the test grid.</summary>
    private const int GridColumns = 2;

    /// <summary>The bytes of the first slice.</summary>
    private const int FirstBytes = 5;

    /// <summary>The bytes of the second slice.</summary>
    private const int SecondBytes = 7;

    /// <summary>The bytes of a footer without a checksum: the 24 bit length.</summary>
    private const int PlainFooter = 3;

    /// <summary>The bytes of a footer with a checksum: the length, the status and the checksum.</summary>
    private const int ProtectedFooter = 8;

    /// <summary>The error status of a slice the encoder marked damaged.</summary>
    private const byte Damaged = 1;

    /// <summary>The length a footer can claim that no packet holds.</summary>
    private const byte Claimed = 200;

    /// <summary>Checks that the slices of a packet are found in order from the end.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TwoProtectedSlices_FindsBoth()
    {
        var first = Ffv1TestSeal.Slice(new byte[FirstBytes]);
        var second = Ffv1TestSeal.Slice(new byte[SecondBytes]);
        var slices = Read([.. first, .. second], parity: true);
        await Assert.That(slices.Count).IsEqualTo(GridColumns);
        await Assert.That(slices[0]).IsEqualTo(new(first.Length, SecondBytes));
        await Assert.That(slices[1]).IsEqualTo(new(0, FirstBytes));
    }

    /// <summary>Checks that a packet without checksums is read with the short footer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PlainSlice_FindsItWithTheShortFooter()
    {
        byte[] packet = [1, 2, 3, 4, 0, 0, FirstBytes - 1];
        var slices = Read(packet, parity: false);
        await Assert.That(slices.Single()).IsEqualTo(new(0, FirstBytes - 1));
        await Assert.That(packet.Length - slices.Single().Length).IsEqualTo(PlainFooter);
    }

    /// <summary>Checks that a packet that holds no slice is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EmptyPacket_ThrowsInvalidData() => await Assert.That(static () => Read([], parity: true)).Throws<InvalidDataException>();

    /// <summary>Checks that a packet shorter than a footer is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PacketShorterThanAFooter_ThrowsInvalidData() => await Assert.That(static () => Read(new byte[ProtectedFooter], parity: true)).Throws<InvalidDataException>();

    /// <summary>Checks that a slice with no length is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SliceWithoutALength_ThrowsInvalidData() =>
        await Assert.That(static () => Read([1, .. Ffv1TestSeal.Slice([])], parity: true)).Throws<InvalidDataException>();

    /// <summary>Checks that a slice whose length is longer than the packet is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SliceLongerThanThePacket_ThrowsInvalidData()
    {
        byte[] packet = [1, 2, 3, 4, 5, 6, 7, 0, 0, Claimed, 0, 0, 0, 0, 0];
        await Assert.That(() => Read(packet, parity: true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that more slices than the grid holds are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MoreSlicesThanTheGrid_ThrowsInvalidData()
    {
        var slice = Ffv1TestSeal.Slice(new byte[FirstBytes]);
        await Assert.That(() => Read([.. slice, .. slice, .. slice], parity: true)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a slice the encoder marked damaged is refused even when its checksum is right.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SliceMarkedDamaged_ThrowsInvalidData() =>
        await Assert.That(static () => Read(Ffv1TestSeal.Slice(new byte[FirstBytes], Damaged), parity: true)).Throws<InvalidDataException>();

    /// <summary>Checks that a slice whose bytes no longer match its checksum is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SliceWithABadChecksum_ThrowsInvalidData()
    {
        var slice = Ffv1TestSeal.Slice(new byte[FirstBytes]);
        slice[0] ^= 1;
        await Assert.That(() => Read(slice, parity: true)).Throws<InvalidDataException>();
    }

    /// <summary>Finds the slices of a packet for a grid of two columns.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="parity">Whether the slices carry checksums.</param>
    /// <returns>The slices, last first.</returns>
    private static List<Ffv1PacketSlicesPacketSlice> Read(byte[] packet, bool parity)
    {
        var configuration = Ffv1ConfigurationReader.Read(new Ffv1TestConfiguration { Columns = GridColumns, Parity = parity ? 1 : 0 }.Build(), Side, Side);
        List<Ffv1PacketSlicesPacketSlice> slices = [];
        Ffv1PacketSlices.Read(packet, configuration, slices, CancellationToken.None);
        return slices;
    }
}
