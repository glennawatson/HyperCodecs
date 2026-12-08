// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks frames whose side channel is 33 bits wide and subframe types the format reserves.</summary>
public sealed class FlacWideFrameTests
{
    /// <summary>The samples of a block.</summary>
    private const int BlockSize = 0x10;

    /// <summary>The header code for a block size stored after the frame number.</summary>
    private const int BlockSizeFollows = 0x06;

    /// <summary>The header code for 44.1 kHz.</summary>
    private const int Rate44100 = 0x09;

    /// <summary>The header code for 32 bit samples.</summary>
    private const int Size32 = 0x07;

    /// <summary>The header code for 16 bit samples.</summary>
    private const int Size16 = 0x04;

    /// <summary>The left-side channel assignment.</summary>
    private const int LeftSide = 0x08;

    /// <summary>The channels of a stereo stream.</summary>
    private const int Stereo = 2;

    /// <summary>The bits of a 16 bit sample.</summary>
    private const int Sixteen = 16;

    /// <summary>The bits of a sample.</summary>
    private const int ThirtyTwo = 32;

    /// <summary>The sample rate of the stream.</summary>
    private const int StreamRate = 44_100;

    /// <summary>The most samples of a block of the stream.</summary>
    private const int StreamMaximumBlock = 0x1000;

    /// <summary>The Rice parameter of the residual.</summary>
    private const int RiceParameter = 0x05;

    /// <summary>The bits of a predictor weight.</summary>
    private const int Precision = 0x02;

    /// <summary>How much the side channel rises each sample.</summary>
    private const int SideStep = 0x1000;

    /// <summary>How much the left channel rises each sample.</summary>
    private const int LeftStep = 7;

    /// <summary>The factor from 32 bit whole numbers to floats.</summary>
    private const float Scale = 1F / (1L << (ThirtyTwo - 1));

    /// <summary>The subframe type of a reserved range between the fixed and linear types.</summary>
    private const int ReservedType = 0x14;

    /// <summary>Checks that a 33 bit side channel coded with a linear predictor gives back left and right.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LinearSideOf33Bits_GivesLeftAndRight()
    {
        var left = new long[BlockSize];
        var side = new long[BlockSize];
        for (var index = 0; index < BlockSize; index++)
        {
            left[index] = index * LeftStep;
            side[index] = index * SideStep;
        }

        var residual = new int[BlockSize - 1];
        for (var index = 1; index < BlockSize; index++)
        {
            residual[index - 1] = (int)(side[index] - side[index - 1]);
        }

        var plan = new LinearPlan([side[0]], Precision, 0, [1]);
        var coded = new CodedResidual(0, 0, [RiceParameter], 0, BlockSize, residual);
        var frame = FlacFrameBuilder.Frame(Fields(LeftSide, Size32), writer =>
        {
            FlacFrameBuilder.Verbatim(writer, ThirtyTwo, left, 0);
            FlacFrameBuilder.Linear(writer, ThirtyTwo + 1, plan, coded);
        });

        var decoded = Decode(frame, ThirtyTwo);
        await Assert.That(decoded.Count).IsEqualTo(BlockSize * Stereo);
        for (var index = 0; index < BlockSize; index++)
        {
            var right = left[index] - side[index];
            await Assert.That(decoded.Samples[index * Stereo]).IsEqualTo(left[index] * Scale);
            await Assert.That(decoded.Samples[(index * Stereo) + 1]).IsEqualTo(right * Scale);
        }
    }

    /// <summary>Checks that a subframe type in the reserved range is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ReservedSubframeType_IsRefused()
    {
        var frame = FlacFrameBuilder.Frame(Fields(0, Size16), static writer => FlacFrameBuilder.SubframeStart(writer, ReservedType, 0));
        await Assert.That(() => Decode(frame, Sixteen)).Throws<InvalidDataException>();
    }

    /// <summary>Makes the header fields of a frame of the block size of these tests.</summary>
    /// <param name="assignment">The channel assignment.</param>
    /// <param name="sizeCode">The sample size code.</param>
    /// <returns>The fields.</returns>
    private static FlacHeaderFields Fields(int assignment, int sizeCode) => new(BlockSizeFollows, Rate44100, assignment, sizeCode, 0) { BlockExtra = [BlockSize - 1] };

    /// <summary>Decodes a frame of a stream with the channels of the frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="bits">The bits of a sample.</param>
    /// <returns>The sound.</returns>
    private static PcmBuffer Decode(byte[] frame, int bits)
    {
        var channels = bits == ThirtyTwo ? Stereo : 1;
        var info = FlacFrameBuilder.StreamInformation(StreamRate, channels, bits, 0, BlockSize, StreamMaximumBlock);
        using var decoder = Required.Value(AudioDecoders.Create(new(0, MediaTrackKind.Audio, MediaCodec.Flac, StreamRate, channels, bits, 0, 0, info)));
        var packet = new MediaPacket();
        frame.CopyTo(packet.Begin(0, frame.Length, 0, 0, true));
        var output = new PcmBuffer();
        decoder.Decode(packet, output);
        return output;
    }
}
