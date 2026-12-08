// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks how mixed high throughput blocks read their first legacy contribution.</summary>
public sealed class Jpeg2000LayerPacketSegmentTests
{
    /// <summary>The pass count of the window.</summary>
    private const int Passes = 1;

    /// <summary>Leaves the block waiting when the first mixed contribution is empty, and switches to legacy when it is not.</summary>
    /// <param name="header">The packet header byte holding the length field.</param>
    /// <param name="pieces">The expected number of recorded contributions.</param>
    /// <param name="legacy">Whether the block is now legacy coded.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x00, 0, false)]
    [Arguments(0x20, 1, true)]
    public async Task ReadBlockSegments_MixedWaitingBlock_ReadsTheLegacyLength(byte header, int pieces, bool legacy)
    {
        const Jpeg2000BlockStyle Style = Jpeg2000HighThroughputCoding.Style | Jpeg2000HighThroughputCoding.MixedStyle;
        var window = new Jpeg2000LayerPacket.SegmentWindow(0, Passes, 0, Jpeg2000Packet.InitialLengthBits);
        var cleanup = Read([header, 0], Style, window, out var count);

        await Assert.That(count).IsEqualTo(pieces);
        await Assert.That(cleanup == Jpeg2000HighThroughputPacket.Cleanup.Legacy).IsEqualTo(legacy);
    }

    /// <summary>Reads one block's segments.</summary>
    /// <param name="header">The packet header bytes.</param>
    /// <param name="style">The block coding style.</param>
    /// <param name="window">The newly included passes.</param>
    /// <param name="count">The number of recorded contributions.</param>
    /// <returns>The resulting state.</returns>
    private static Jpeg2000HighThroughputPacket.Cleanup Read(scoped ReadOnlySpan<byte> header, Jpeg2000BlockStyle style, Jpeg2000LayerPacket.SegmentWindow window, out int count)
    {
        scoped var bits = new Jpeg2000PacketHeaderBits(header);
        Span<Jpeg2000LayerPacket.Pending> initial = stackalloc Jpeg2000LayerPacket.Pending[Passes];
        scoped var pieces = new Jpeg2000LayerBuffer<Jpeg2000LayerPacket.Pending>(initial);
        var cleanup = Jpeg2000LayerPacket.ReadBlockSegments(ref bits, style, window, Jpeg2000HighThroughputPacket.Cleanup.Waiting, ref pieces);
        count = pieces.Items.Length;
        pieces.Dispose();
        return cleanup;
    }
}
