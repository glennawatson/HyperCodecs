// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Opus;

namespace HyperCodecs.Tests;

/// <summary>Tests the packets the Opus packet reader must refuse, and the long padding it must accept.</summary>
public sealed class OpusPacketDamageTests
{
    /// <summary>A CELT full band 20 ms mono table of contents with one frame.</summary>
    private const byte CeltSingle = 0xF8;

    /// <summary>A SILK wide band 60 ms mono table of contents with two frames of different sizes.</summary>
    private const byte SilkTwoUnequal = 0x5A;

    /// <summary>A hybrid super wide 10 ms mono table of contents with the arbitrary count header.</summary>
    private const byte HybridArbitrary = 0x63;

    /// <summary>A SILK wide band 60 ms mono table of contents with the arbitrary count header.</summary>
    private const byte SilkArbitrary = 0x1B;

    /// <summary>An arbitrary count header of one frame with padding.</summary>
    private const byte OneFramePadded = 0x41;

    /// <summary>An arbitrary count header of two frames with coded lengths.</summary>
    private const byte TwoFramesVariable = 0x82;

    /// <summary>The padding byte that says another follows.</summary>
    private const byte PaddingContinues = 0xFF;

    /// <summary>The bytes of padding a continued padding byte and a one add up to.</summary>
    private const int LongPadding = 255;

    /// <summary>The longest frame in bytes, and one more.</summary>
    private const int TooLongFrame = 1_276;

    /// <summary>A coded length longer than the bytes that follow it.</summary>
    private const byte LongLength = 9;

    /// <summary>The arbitrary count header of three equal frames.</summary>
    private const byte ThreeFrames = 3;

    /// <summary>A first length byte that needs a second.</summary>
    private const byte NeedsSecondByte = 0xFC;

    /// <summary>The offset of the frame in the long padding packet: the table of contents, the header and two padding bytes.</summary>
    private const int LongPaddingFrameAt = 4;

    /// <summary>Checks that a packet that is damaged in one of the ways of the case is refused instead of read past its end.</summary>
    /// <param name="kind">The damage.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PacketDamage.NoLengthForTwoFrames)]
    [Arguments(PacketDamage.LengthMissingItsSecondByte)]
    [Arguments(PacketDamage.NoCountHeader)]
    [Arguments(PacketDamage.PaddingLengthMissing)]
    [Arguments(PacketDamage.PaddingLongerThanThePacket)]
    [Arguments(PacketDamage.NoLengthForVariableFrames)]
    [Arguments(PacketDamage.LengthsLongerThanThePacket)]
    [Arguments(PacketDamage.FrameLongerThanTheLimit)]
    [Arguments(PacketDamage.TooManySamples)]
    public async Task TryParse_Damage_IsRefused(PacketDamage kind)
    {
        var frames = new OpusFrame[OpusPacket.MaximumFrames];

        await Assert.That(OpusPacket.TryParse(Build(kind), frames, out _)).IsFalse();
    }

    /// <summary>Checks that padding that takes two bytes to code is left off the end of the packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryParse_PaddingOfTwoBytes_LeavesThePaddingOut()
    {
        var packet = new byte[LongPaddingFrameAt + 1 + LongPadding];
        packet[0] = HybridArbitrary;
        packet[1] = OneFramePadded;
        packet[2] = PaddingContinues;
        packet[3] = 1;
        var frames = new OpusFrame[OpusPacket.MaximumFrames];

        var succeeded = OpusPacket.TryParse(packet, frames, out var information);

        await Assert.That(succeeded).IsTrue();
        await Assert.That(information.FrameCount).IsEqualTo(1);
        await Assert.That(frames[0]).IsEqualTo(new(LongPaddingFrameAt, 1));
    }

    /// <summary>Builds a packet with a kind of damage.</summary>
    /// <param name="kind">The damage.</param>
    /// <returns>The packet.</returns>
    private static byte[] Build(PacketDamage kind) => kind switch
    {
        PacketDamage.NoLengthForTwoFrames => [SilkTwoUnequal],
        PacketDamage.LengthMissingItsSecondByte => [SilkTwoUnequal, NeedsSecondByte],
        PacketDamage.NoCountHeader => [HybridArbitrary],
        PacketDamage.PaddingLengthMissing => [HybridArbitrary, OneFramePadded],
        PacketDamage.PaddingLongerThanThePacket => [HybridArbitrary, OneFramePadded, PaddingContinues, 1, 1],
        PacketDamage.NoLengthForVariableFrames => [HybridArbitrary, TwoFramesVariable],
        PacketDamage.LengthsLongerThanThePacket => [HybridArbitrary, TwoFramesVariable, LongLength, 1],
        PacketDamage.FrameLongerThanTheLimit => [.. new byte[] { CeltSingle }, .. new byte[TooLongFrame]],
        _ => [SilkArbitrary, ThreeFrames, 0x01, 0x02, 0x03],
    };
}
