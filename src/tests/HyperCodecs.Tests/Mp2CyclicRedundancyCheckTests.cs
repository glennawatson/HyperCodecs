// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Mp2;
using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>Checks the check of protected frames against the one the test frame builder works out bit by bit.</summary>
public sealed class Mp2CyclicRedundancyCheckTests
{
    /// <summary>The seed of the frames.</summary>
    private const int Seed = 31;

    /// <summary>The bit rate code of 256 kilobits a second in layer 2.</summary>
    private const int LayerTwo256 = 12;

    /// <summary>The bit rate code of 384 kilobits a second in layer 1.</summary>
    private const int LayerOne384 = 12;

    /// <summary>The number of layer 2.</summary>
    private const int LayerTwo = 2;

    /// <summary>The number of layer 1.</summary>
    private const int LayerOne = 1;

    /// <summary>The mode extensions of joint stereo.</summary>
    private const int Extensions = 4;

    /// <summary>The most bits any frame of these tests has, so a protected length past it cannot match.</summary>
    private const long PastTheFrame = 1L << 40;

    /// <summary>The indexes of the bytes whose change breaks a check: the protected part of the header, the check and the first covered byte.</summary>
    private static readonly byte[] ProtectedBytes = [0x02, 0x03, 0x04, 0x05, 0x06];

    /// <summary>Checks that a frame's check matches the bits the frame's own bit allocation takes, in both layers, and for every joint stereo bound.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="mode">The channel mode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(2, 0)]
    [Arguments(2, 1)]
    [Arguments(2, 3)]
    [Arguments(1, 0)]
    [Arguments(1, 1)]
    [Arguments(1, 3)]
    public async Task Matches_ForTheBitsOfTheAllocation_IsTrue(int layer, int mode)
    {
        for (var extension = 0; extension < Extensions; extension++)
        {
            var specification = new Mp2TestFrameSpecification(layer, MpegVersion.Mpeg1, 0, layer == LayerTwo ? LayerTwo256 : LayerOne384, mode, extension, true, false, 0, Seed + extension);
            var frame = Mp2TestFrames.Build(specification);

            await Assert.That(Mp2CyclicRedundancyCheck.Matches(frame, AllocationBits(frame, layer))).IsTrue();
        }
    }

    /// <summary>Checks that a changed bit in the header, in the covered bits, or in the stored check fails, and that bits past the frame cannot match.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Matches_ChangedBits_IsFalse()
    {
        var frame = Mp2TestFrames.Build(new(LayerTwo, MpegVersion.Mpeg1, 0, LayerTwo256, 0, 0, true, false, 0, Seed));
        var bits = AllocationBits(frame, LayerTwo);

        await Assert.That(Mp2CyclicRedundancyCheck.Matches(frame, bits)).IsTrue();
        foreach (var index in ProtectedBytes)
        {
            var damaged = frame.ToArray();
            damaged[index] ^= 1;
            await Assert.That(Mp2CyclicRedundancyCheck.Matches(damaged, bits)).IsFalse();
        }

        await Assert.That(Mp2CyclicRedundancyCheck.Matches(frame, PastTheFrame)).IsFalse();
    }

    /// <summary>Reads a frame's bit allocation to find how many bits its check covers.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="layer">The layer.</param>
    /// <returns>The bits.</returns>
    private static long AllocationBits(byte[] frame, int layer)
    {
        var state = new Mp2FrameState();
        var reader = new MostSignificantBitReader(frame.AsSpan(Mp3FrameHeader.Length + Mp3FrameHeader.CyclicRedundancyCheckLength));
        _ = Mp3FrameHeader.TryParse(frame, out var header);
        if (layer == LayerOne)
        {
            Mp2Layer1.ReadAllocation(ref reader, header, state);
        }
        else
        {
            Mp2Layer2.ReadAllocation(ref reader, header, Mp2Tables.Kilobits(header, frame.Length), state);
        }

        return reader.BitPosition;
    }
}
