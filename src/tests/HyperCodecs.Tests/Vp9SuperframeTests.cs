// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Tests;

/// <summary>Checks that the VP9 superframe index is parsed and every damaged index is refused.</summary>
public sealed class Vp9SuperframeTests
{
    /// <summary>The number of frames the indexed packets hold.</summary>
    private const int FrameCount = 2;

    /// <summary>The number of bytes in an unindexed packet.</summary>
    private const int PlainLength = 3;

    /// <summary>Checks that an empty packet is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EmptyPacket_ThrowsInvalidData()
    {
        var lengths = new int[Vp9Superframe.MaximumFrames];
        await Assert.That(() => Vp9Superframe.Read([], lengths)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a packet without an index is one frame.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PacketWithoutIndex_IsOneFrame()
    {
        var lengths = new int[Vp9Superframe.MaximumFrames];
        var count = Vp9Superframe.Read(Convert.FromHexString("010203"), lengths);
        await Assert.That(count).IsEqualTo(1);
        await Assert.That(lengths[0]).IsEqualTo(PlainLength);
    }

    /// <summary>Checks that indexes with one-byte and two-byte sizes give the frame lengths.</summary>
    /// <param name="packetHex">The packet in hex.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("010203C10102C1")]
    [Arguments("010203C901000200C9")]
    public async Task Read_IndexedPacket_ReturnsEachFrameLength(string packetHex)
    {
        var lengths = new int[Vp9Superframe.MaximumFrames];
        var count = Vp9Superframe.Read(Convert.FromHexString(packetHex), lengths);
        await Assert.That(count).IsEqualTo(FrameCount);
        await Assert.That(lengths[0]).IsEqualTo(1);
        await Assert.That(lengths[1]).IsEqualTo(FrameCount);
    }

    /// <summary>Checks that an index that does not fit, has no leading marker, holds a zero size, a size past the payload, or leaves payload bytes over is refused.</summary>
    /// <param name="packetHex">The damaged packet in hex.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("C1")]
    [Arguments("010203000102C1")]
    [Arguments("010203C10003C1")]
    [Arguments("010203C10901C1")]
    [Arguments("010203C10101C1")]
    public async Task Read_DamagedIndex_ThrowsInvalidData(string packetHex)
    {
        var lengths = new int[Vp9Superframe.MaximumFrames];
        var packet = Convert.FromHexString(packetHex);
        await Assert.That(() => Vp9Superframe.Read(packet, lengths)).Throws<InvalidDataException>();
    }
}
