// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Opus;

namespace HyperCodecs.Tests;

/// <summary>Tests how the end of an Opus frame is read for a redundant frame, built with the range encoder so each case is exact.</summary>
public sealed class OpusRedundancyTests
{
    /// <summary>The bytes of the frames the tests read.</summary>
    private const int FrameBytes = 100;

    /// <summary>The probability the redundancy flag is coded with.</summary>
    private const int FlagOdds = 12;

    /// <summary>The values the length of a redundant frame is coded among.</summary>
    private const uint LengthRange = 256;

    /// <summary>A coded length that leaves most of the frame to the layers before.</summary>
    private const uint ShortLength = 10;

    /// <summary>The bytes the shortest redundant frame adds to its coded length.</summary>
    private const int LengthBase = 2;

    /// <summary>A coded length that is longer than the whole frame.</summary>
    private const uint LongLength = 200;

    /// <summary>The bytes of a frame too short to have a redundant frame.</summary>
    private const int TinyFrame = 3;

    /// <summary>Checks that a hybrid frame with a redundant frame that fits has it cut off the end.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRedundancy_HybridFrameWithAFittingRedundantFrame_CutsItOff()
    {
        var redundancy = ReadHybrid(true, ShortLength, FrameBytes);

        await Assert.That(redundancy.Present).IsTrue();
        await Assert.That(redundancy.Bytes).IsEqualTo((int)ShortLength + LengthBase);
        await Assert.That(redundancy.KeptLength).IsEqualTo(FrameBytes - (int)ShortLength - LengthBase);
        await Assert.That(redundancy.CeltToSilk).IsTrue();
    }

    /// <summary>Checks that a redundant frame longer than the frame is ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRedundancy_HybridFrameWithALengthPastTheFrame_HasNone()
    {
        var redundancy = ReadHybrid(true, LongLength, FrameBytes);

        await Assert.That(redundancy.Present).IsFalse();
        await Assert.That(redundancy.KeptLength).IsEqualTo(FrameBytes);
    }

    /// <summary>Checks that a hybrid frame whose flag says there is no redundant frame has none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRedundancy_HybridFrameWithTheFlagOff_HasNone() => await Assert.That(ReadHybrid(false, ShortLength, FrameBytes).Present).IsFalse();

    /// <summary>Checks that a frame with too few bits left for a redundant frame has none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRedundancy_FrameWithNoRoom_HasNone() => await Assert.That(ReadHybrid(true, ShortLength, TinyFrame).Present).IsFalse();

    /// <summary>Checks that a frame of SILK alone with bytes to spare ends with a redundant frame that takes the rest.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRedundancy_SilkFrameWithBytesToSpare_TakesTheRest()
    {
        var redundancy = ReadSilk(FrameBytes);

        await Assert.That(redundancy.Present).IsTrue();
        await Assert.That(redundancy.KeptLength + redundancy.Bytes).IsEqualTo(FrameBytes);
    }

    /// <summary>Reads the end of a hybrid frame built with a flag and a coded length.</summary>
    /// <param name="flag">Whether the redundancy flag is set.</param>
    /// <param name="length">The coded length of the redundant frame.</param>
    /// <param name="bytes">The bytes of the frame.</param>
    /// <returns>The redundancy.</returns>
    private static OpusRedundancy ReadHybrid(bool flag, uint length, int bytes)
    {
        var encoder = new OpusRangeEncoder(bytes);
        encoder.EncodeBit(flag, FlagOdds);
        encoder.EncodeBit(true, 1);
        encoder.EncodeUnsigned(length, LengthRange);
        var frame = encoder.Finish();
        var decoder = new OpusRangeDecoder(frame);
        return OpusFrameDecoder.ReadRedundancy(ref decoder, frame.Length, true);
    }

    /// <summary>Reads the end of a frame of SILK alone that has a flag bit and nothing else.</summary>
    /// <param name="bytes">The bytes of the frame.</param>
    /// <returns>The redundancy.</returns>
    private static OpusRedundancy ReadSilk(int bytes)
    {
        var encoder = new OpusRangeEncoder(bytes);
        encoder.EncodeBit(true, 1);
        var frame = encoder.Finish();
        var decoder = new OpusRangeDecoder(frame);
        return OpusFrameDecoder.ReadRedundancy(ref decoder, frame.Length, false);
    }
}
