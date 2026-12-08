// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Opus;

namespace HyperCodecs.Tests;

/// <summary>Tests the checks and the edge cases of the Opus CELT layer that a frame from a real encoder does not reach.</summary>
public sealed class CeltInternalsTests
{
    /// <summary>The samples of a frame of 2.5 ms.</summary>
    private const int ShortestFrame = 120;

    /// <summary>A sample count no CELT frame has.</summary>
    private const int NotAFrameSize = 100;

    /// <summary>The bytes of the longest frame, and one more.</summary>
    private const int TooManyBytes = CeltDecoder.MaximumFrameBytes + 1;

    /// <summary>The bytes of a frame that is read as lost.</summary>
    private const int LostBytes = 1;

    /// <summary>The value the output is filled with before a lost frame clears it.</summary>
    private const float Filler = 1F;

    /// <summary>The entries of the band in the reshaping test.</summary>
    private const int BandSize = 8;

    /// <summary>The entries of a band of an odd size.</summary>
    private const int OddBandSize = 9;

    /// <summary>The time-frequency change that splits a long block.</summary>
    private const int SplitChange = -1;

    /// <summary>The bytes of the packets the post-filter search tries.</summary>
    private const int SearchBytes = 8;

    /// <summary>The multiplier of the generator the post-filter search uses.</summary>
    private const int Multiplier = 1_103_515_245;

    /// <summary>The increment of the generator the post-filter search uses.</summary>
    private const int Increment = 12_345;

    /// <summary>The first number the post-filter search starts from.</summary>
    private const int SearchSeed = 12_345;

    /// <summary>The most packets the post-filter search tries.</summary>
    private const int SearchLimit = 200;

    /// <summary>Checks that a frame of a size, length or output that CELT cannot use is refused.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CeltFault.UnknownSize)]
    [Arguments(CeltFault.TooLong)]
    [Arguments(CeltFault.OutputTooShort)]
    public async Task Decode_Fault_IsInvalidData(CeltFault fault) => await Assert.That(() => DecodeWithFault(fault)).Throws<InvalidDataException>();

    /// <summary>Checks that a frame of one byte or none is played as silence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LostFrame_IsSilence()
    {
        var pcm = new float[ShortestFrame];
        Array.Fill(pcm, Filler);
        new CeltDecoder(1).Decode(new byte[LostBytes], ShortestFrame, 1, pcm);

        await Assert.That(Array.TrueForAll(pcm, static sample => sample == 0F)).IsTrue();
    }

    /// <summary>Checks that a long block is split into short ones when its time-frequency change asks for it and nothing else does.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Prepare_SplitOfALongBlock_ReshapesTheFoldedBand()
    {
        var reshape = PrepareLongBlock();

        await Assert.That(reshape.Blocks).IsGreaterThan(1);
        await Assert.That(reshape.TimeDivide).IsGreaterThan(0);
    }

    /// <summary>Checks that a band of an odd size, or one that is not split, is not copied for reshaping.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Prepare_BandsThatNeedNoReshaping_AreNotSplit()
    {
        await Assert.That(PrepareWith(OddBandSize, 0).TimeDivide).IsEqualTo(0);
        await Assert.That(PrepareWith(OddBandSize, SplitChange).TimeDivide).IsEqualTo(0);
        await Assert.That(PrepareWith(BandSize, 0).TimeDivide).IsEqualTo(0);
    }

    /// <summary>Checks that a post-filter that is read when no bits are left for its tap set has tap set zero.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadPostFilter_NoBitsForTheTapSet_UsesTapSetZero() => await Assert.That(FindPostFilterWithoutTapSet()).IsTrue();

    /// <summary>Decodes a frame with a fault.</summary>
    /// <param name="fault">The fault.</param>
    private static void DecodeWithFault(CeltFault fault)
    {
        var decoder = new CeltDecoder(1);
        switch (fault)
        {
            case CeltFault.UnknownSize:
            {
                decoder.Decode(new byte[LostBytes + 1], NotAFrameSize, 1, new float[NotAFrameSize]);
                break;
            }

            case CeltFault.TooLong:
            {
                decoder.Decode(new byte[TooManyBytes], ShortestFrame, 1, new float[ShortestFrame]);
                break;
            }

            default:
            {
                decoder.Decode(new byte[LostBytes + 1], ShortestFrame, 1, new float[ShortestFrame - 1]);
                break;
            }
        }
    }

    /// <summary>Prepares a band of one long block for a change.</summary>
    /// <param name="size">The entries in the band.</param>
    /// <param name="change">The time-frequency change.</param>
    /// <returns>What was done.</returns>
    private static CeltReshape PrepareWith(int size, int change)
    {
        var folded = new float[size];
        var scratch = new float[size];
        var lowband = folded.AsSpan();
        var fill = 1;
        return CeltTimeFrequency.Prepare(size, 1, change, ref fill, ref lowband, scratch);
    }

    /// <summary>Prepares a long block of a band for a split.</summary>
    /// <returns>What was done.</returns>
    private static CeltReshape PrepareLongBlock()
    {
        var folded = new float[BandSize];
        var scratch = new float[BandSize];
        var lowband = folded.AsSpan();
        var fill = 1;
        return CeltTimeFrequency.Prepare(BandSize, 1, SplitChange, ref fill, ref lowband, scratch);
    }

    /// <summary>Looks for a packet that begins with a post-filter and reads it with no bits left for the tap set.</summary>
    /// <returns><see langword="true"/> when one is found and its tap set is zero.</returns>
    private static bool FindPostFilterWithoutTapSet()
    {
        var state = SearchSeed;
        var bytes = new byte[SearchBytes];
        for (var attempt = 0; attempt < SearchLimit; attempt++)
        {
            for (var index = 0; index < bytes.Length; index++)
            {
                state = unchecked((state * Multiplier) + Increment);
                bytes[index] = (byte)(state >> 16);
            }

            var decoder = new OpusRangeDecoder(bytes);
            var settings = CeltSideInformation.ReadPostFilter(ref decoder, 1);
            if (settings.Gain > 0F)
            {
                return settings.Tapset == 0;
            }
        }

        return false;
    }
}
