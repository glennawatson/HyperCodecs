// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;

namespace HyperCodecs.Tests;

/// <summary>Tests how the header of a packetized elementary stream packet is read.</summary>
public sealed class MpegPacketizedElementaryStreamPayloadHeadersTests
{
    /// <summary>The bytes of an MPEG-2 header without optional fields.</summary>
    private const int FixedHeader = 3;

    /// <summary>Checks that an MPEG-2 header that is too short, or that says the payload is scrambled, is refused.</summary>
    /// <param name="body">The bytes after the packet length.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[] { 0x80, 0x00 })]
    [Arguments(new byte[] { 0xB0, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x80, 0x00, 0x05, 0x00 })]
    public async Task TryRead_ShortOrScrambledMpeg2Header_ReturnsFalse(byte[] body) =>
        await Assert.That(MpegPacketizedElementaryStreamPayloadHeaders.TryRead(body, out _)).IsFalse();

    /// <summary>Checks that an MPEG-1 buffer descriptor with no timestamp indicator after it is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_Mpeg1BufferDescriptorAtTheEnd_ReturnsFalse() =>
        await Assert.That(MpegPacketizedElementaryStreamPayloadHeaders.TryRead([0x40, 0x00], out _)).IsFalse();

    /// <summary>Checks that an empty body is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_EmptyBody_ReturnsFalse() => await Assert.That(MpegPacketizedElementaryStreamPayloadHeaders.TryRead([], out _)).IsFalse();

    /// <summary>Checks that an MPEG-2 header without timestamps gives the payload offset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_Mpeg2HeaderWithoutTimestamps_GivesThePayloadOffset()
    {
        var found = MpegPacketizedElementaryStreamPayloadHeaders.TryRead([0x80, 0x00, 0x00, 0x01], out var header);
        await Assert.That(found).IsTrue();
        await Assert.That(header.PayloadOffset).IsEqualTo(FixedHeader);
    }
}
