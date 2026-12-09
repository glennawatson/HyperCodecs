// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests the FLAC decoder with frames built field by field, covering every kind of subframe, residual and stereo coding and every refusal.</summary>
public sealed class FlacCraftedFrameTests
{
    /// <summary>The samples in every frame of these tests.</summary>
    private const int BlockSize = 0x10;

    /// <summary>The sample rate code of 44.1 kHz.</summary>
    private const int Rate44100 = 0x09;

    /// <summary>The block size code that says an 8 bit size follows.</summary>
    private const int BlockSizeFollows = 0x06;

    /// <summary>The sample size code of 16 bits.</summary>
    private const int Size16 = 0x04;

    /// <summary>The sample size code of 24 bits.</summary>
    private const int Size24 = 0x06;

    /// <summary>The sample size code of 32 bits.</summary>
    private const int Size32 = 0x07;

    /// <summary>The bits of a 16 bit sample.</summary>
    private const int Sixteen = 0x10;

    /// <summary>The bits of a 24 bit sample.</summary>
    private const int TwentyFour = 0x18;

    /// <summary>The bits of a 32 bit sample.</summary>
    private const int ThirtyTwo = 0x20;

    /// <summary>The left and side channel assignment.</summary>
    private const int LeftSide = 0x08;

    /// <summary>The side and right channel assignment.</summary>
    private const int SideRight = 0x09;

    /// <summary>The mid and side channel assignment.</summary>
    private const int MidSide = 0x0A;

    /// <summary>The scale of a 16 bit sample.</summary>
    private const float Scale16 = 32768F;

    /// <summary>The largest error allowed between a decoded sample and the expected one.</summary>
    private const float Tolerance = 1E-6F;

    /// <summary>The sample rate of the stream information.</summary>
    private const int StreamRate = 44_100;

    /// <summary>The largest block of the stream information.</summary>
    private const int StreamMaximumBlock = 0x1000;

    /// <summary>The bits of an escaped partition's values.</summary>
    private const int EscapeWidth = 0x08;

    /// <summary>The bits of the coefficients of the large weight test.</summary>
    private const int WidePrecision = 0x0F;

    /// <summary>The shift of the large weight test.</summary>
    private const int WideShift = 0x0A;

    /// <summary>The six channels of the multichannel test.</summary>
    private const int SixChannels = 0x06;

    /// <summary>The weights of the fixed predictors of orders 0 to 4, the nearest sample first.</summary>
    private static readonly long[][] FixedWeights = [[], [0x01], [0x02, -0x01], [0x03, -0x03, 0x01], [0x04, -0x06, 0x04, -0x01]];

    /// <summary>Checks that a frame with each fault is refused as invalid data.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FlacFault.SubframePadding)]
    [Arguments(FlacFault.ReservedSubframeType)]
    [Arguments(FlacFault.AllBitsWasted)]
    [Arguments(FlacFault.OrderLargerThanBlock)]
    [Arguments(FlacFault.ForbiddenPrecision)]
    [Arguments(FlacFault.NegativeShift)]
    [Arguments(FlacFault.ReservedResidualMethod)]
    [Arguments(FlacFault.PartitionSmallerThanOrder)]
    [Arguments(FlacFault.PartitionsDoNotDivideTheBlock)]
    [Arguments(FlacFault.ResidualCutShort)]
    [Arguments(FlacFault.RiceCodeTooLong)]
    [Arguments(FlacFault.BadHeader)]
    [Arguments(FlacFault.FrameTooShort)]
    [Arguments(FlacFault.WrongChannelCount)]
    [Arguments(FlacFault.VerbatimCutShort)]
    [Arguments(FlacFault.FixedOrderLargerThanBlock)]
    [Arguments(FlacFault.LinearOrderLargerThanBlock)]
    [Arguments(FlacFault.RiceValueTooLarge)]
    public async Task Decode_Fault_IsInvalidData(FlacFault fault)
    {
        var frame = FlacFaultFrames.Build(fault);

        await Assert.That(() => DecodeMono(frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a constant subframe, with and without wasted bits, fills the block.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ConstantSubframes_FillTheBlock()
    {
        var plain = DecodeMono(Mono(Size16, static writer => FlacFrameBuilder.Constant(writer, Sixteen, 0x123, 0)));
        var wasted = DecodeMono(Mono(Size16, static writer => FlacFrameBuilder.Constant(writer, Sixteen - 0x03, 0x11, 0x03)));

        await Assert.That(Matches(plain, Repeat(0x123, BlockSize), Sixteen)).IsTrue();
        await Assert.That(Matches(wasted, Repeat(0x11 << 0x03, BlockSize), Sixteen)).IsTrue();
    }

    /// <summary>Checks that a verbatim subframe, with wasted bits, is read back.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_VerbatimSubframe_IsReadBack()
    {
        var values = Ramp(0x03, -0x20);
        var plain = DecodeMono(Mono(Size16, writer => FlacFrameBuilder.Verbatim(writer, Sixteen, values, 0)));
        var wasted = DecodeMono(Mono(Size16, writer => FlacFrameBuilder.Verbatim(writer, Sixteen - 0x02, values, 0x02)));

        await Assert.That(Matches(plain, values, Sixteen)).IsTrue();
        await Assert.That(Matches(wasted, [.. values.Select(static value => value << 0x02)], Sixteen)).IsTrue();
    }

    /// <summary>Checks that fixed predictors of every order restore the samples they were made from.</summary>
    /// <param name="order">The order of the predictor.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task Decode_FixedPredictor_RestoresTheSamples(int order)
    {
        var samples = Ramp(0x07, 0x05);
        var residual = FixedResidual(samples, order);
        var coded = new CodedResidual(0, 0, [0x03], 0, BlockSize, residual);
        var frame = Mono(Size16, writer => FlacFrameBuilder.Fixed(writer, Sixteen, order, [.. samples.Take(order)], coded));

        await Assert.That(Matches(DecodeMono(frame), samples, Sixteen)).IsTrue();
    }

    /// <summary>Checks that residual partitions of each kind are read: several Rice partitions, an escaped one, an escaped one of no bits and the second method.</summary>
    /// <param name="kind">The kind of partitioning.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PartitionKind.FourRice)]
    [Arguments(PartitionKind.EscapedPartition)]
    [Arguments(PartitionKind.EscapedZeroBits)]
    [Arguments(PartitionKind.SecondMethod)]
    public async Task Decode_ResidualPartitions_AreRead(PartitionKind kind)
    {
        var samples = Ramp(0x01, 0x00);
        const int Order = 1;
        var residual = FixedResidual(samples, Order);
        CodedResidual coded = kind switch
        {
            PartitionKind.FourRice => new(0, 0x02, [0x01, 0x02, 0x01, 0x03], 0, BlockSize, residual),
            PartitionKind.EscapedPartition => new(0, 0x01, [FlacFrameBuilder.Escaped, 0x02], EscapeWidth, BlockSize, residual),
            PartitionKind.EscapedZeroBits => new(0, 0x01, [FlacFrameBuilder.Escaped, 0x02], 0, BlockSize, residual),
            _ => new(1, 0x01, [0x02, 0x03], 0, BlockSize, residual),
        };
        var frame = Mono(Size16, writer => FlacFrameBuilder.Fixed(writer, Sixteen, Order, [samples[0]], coded));
        var decoded = DecodeMono(frame);

        await Assert.That(decoded.Count).IsEqualTo(BlockSize);
        if (kind != PartitionKind.EscapedZeroBits)
        {
            await Assert.That(Matches(decoded, samples, Sixteen)).IsTrue();
        }
    }

    /// <summary>Checks that linear predictors restore the samples, for orders two and three and for weights large enough to need the wide sum.</summary>
    /// <param name="kind">The kind of predictor.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LinearKind.OrderTwo)]
    [Arguments(LinearKind.OrderThree)]
    [Arguments(LinearKind.LargeWeights)]
    public async Task Decode_LinearPredictor_RestoresTheSamples(LinearKind kind)
    {
        var samples = Ramp(0x05, 0x02);
        var bits = kind == LinearKind.LargeWeights ? TwentyFour : Sixteen;
        var sizeCode = kind == LinearKind.LargeWeights ? Size24 : Size16;
        var coefficients = kind switch
        {
            LinearKind.OrderTwo => new[] { 0x01, 0x00 },
            LinearKind.OrderThree => [0x01, 0x00, 0x00],
            _ => new[] { 0x3000, -0x1000 },
        };
        var shift = kind == LinearKind.LargeWeights ? WideShift : 0;
        var precision = kind == LinearKind.LargeWeights ? WidePrecision : 0x02;
        var order = coefficients.Length;
        var residual = LinearResidual(samples, coefficients, shift);
        var plan = new LinearPlan([.. samples.Take(order)], precision, shift, coefficients);
        var coded = new CodedResidual(0, 0, [0x05], 0, BlockSize, residual);
        var frame = Mono(sizeCode, writer => FlacFrameBuilder.Linear(writer, bits, plan, coded));

        await Assert.That(Matches(DecodeMono(frame), samples, bits)).IsTrue();
    }

    /// <summary>Checks that each way of coding two channels together gives back the left and right channels, at 16 and 32 bits.</summary>
    /// <param name="assignment">The channel assignment.</param>
    /// <param name="bits">The bits of a sample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LeftSide, Sixteen)]
    [Arguments(SideRight, Sixteen)]
    [Arguments(MidSide, Sixteen)]
    [Arguments(LeftSide, ThirtyTwo)]
    [Arguments(SideRight, ThirtyTwo)]
    [Arguments(MidSide, ThirtyTwo)]
    public async Task Decode_StereoAssignments_GiveLeftAndRight(int assignment, int bits)
    {
        var left = Ramp(0x0B, -0x30);
        var right = Ramp(-0x07, 0x40);
        var frame = Stereo(assignment, bits, left, right);
        var decoded = Decode(Info(0x02, bits), frame);
        var expected = new long[BlockSize * 0x02];
        for (var index = 0; index < BlockSize; index++)
        {
            expected[index * 0x02] = left[index];
            expected[(index * 0x02) + 1] = right[index];
        }

        await Assert.That(Matches(decoded, expected, bits)).IsTrue();
    }

    /// <summary>Checks that a frame of more than two independent channels is decoded.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SixIndependentChannels_AreInterleaved()
    {
        var header = new FlacHeaderFields(BlockSizeFollows, Rate44100, SixChannels - 1, Size16, 0) { BlockExtra = [BlockSize - 1] };
        var frame = FlacFrameBuilder.Frame(header, static writer =>
        {
            for (var channel = 0; channel < SixChannels; channel++)
            {
                FlacFrameBuilder.Constant(writer, Sixteen, channel + 1, 0);
            }
        });
        var decoded = Decode(Info(SixChannels, Sixteen), frame);

        await Assert.That(decoded.Count).IsEqualTo(BlockSize * SixChannels);
        await Assert.That(decoded.Samples[SixChannels - 1]).IsEqualTo(SixChannels / Scale16).Within(Tolerance);
    }

    /// <summary>Checks that a decoder is not made when the stream information is too short, and that resetting a decoder changes nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_ShortStreamInformation_GivesNoDecoder()
    {
        var shortInfo = new MediaTrack(0, MediaTrackKind.Audio, MediaCodec.Flac, StreamRate, 1, Sixteen, 0, 0, new byte[0x04]);
        using var decoder = Required.Value(AudioDecoders.Create(new(0, MediaTrackKind.Audio, MediaCodec.Flac, StreamRate, 1, Sixteen, 0, 0, Info(1, Sixteen))));
        decoder.Reset();

        await Assert.That(AudioDecoders.Create(shortInfo)).IsNull();
    }

    /// <summary>Checks that null arguments to the decoder are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NullArguments_Throw()
    {
        using var decoder = Required.Value(AudioDecoders.Create(new(0, MediaTrackKind.Audio, MediaCodec.Flac, StreamRate, 1, Sixteen, 0, 0, Info(1, Sixteen))));

        await Assert.That(() => decoder.Decode(TestArguments.Null<MediaPacket>(), new())).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Decode(new(), TestArguments.Null<PcmBuffer>())).Throws<ArgumentNullException>();
    }

    /// <summary>Builds the stream information of a stream of the rate of these tests.</summary>
    /// <param name="channels">The channels.</param>
    /// <param name="bits">The bits of a sample.</param>
    /// <returns>The block's bytes.</returns>
    private static byte[] Info(int channels, int bits) => FlacFrameBuilder.StreamInformation(StreamRate, channels, bits, 0, BlockSize, StreamMaximumBlock);

    /// <summary>Makes the header fields of a frame of the block size of these tests.</summary>
    /// <param name="assignment">The channel assignment.</param>
    /// <param name="sizeCode">The sample size code.</param>
    /// <returns>The fields.</returns>
    private static FlacHeaderFields Fields(int assignment, int sizeCode) => new(BlockSizeFollows, Rate44100, assignment, sizeCode, 0) { BlockExtra = [BlockSize - 1] };

    /// <summary>Builds a mono frame.</summary>
    /// <param name="sizeCode">The sample size code.</param>
    /// <param name="subframe">Writes the subframe.</param>
    /// <returns>The frame.</returns>
    private static byte[] Mono(int sizeCode, Action<FlacBitWriter> subframe) => FlacFrameBuilder.Frame(Fields(0, sizeCode), subframe);

    /// <summary>Decodes a mono frame of 16 bit sound.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The sound.</returns>
    private static PcmBuffer DecodeMono(byte[] frame) => Decode(Info(1, Sixteen), frame);

    /// <summary>Decodes a frame with a decoder made from stream information.</summary>
    /// <param name="info">The stream information block.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>The sound.</returns>
    private static PcmBuffer Decode(byte[] info, byte[] frame)
    {
        using var decoder = Required.Value(AudioDecoders.Create(new(0, MediaTrackKind.Audio, MediaCodec.Flac, StreamRate, 1, Sixteen, 0, 0, info)));
        var packet = new MediaPacket();
        frame.CopyTo(packet.Begin(0, frame.Length, 0, 0, true));
        var output = new PcmBuffer();
        decoder.Decode(packet, output);
        return output;
    }

    /// <summary>Builds a stereo frame from a left and a right channel in an assignment, with verbatim subframes.</summary>
    /// <param name="assignment">The channel assignment.</param>
    /// <param name="bits">The bits of a sample.</param>
    /// <param name="left">The left channel.</param>
    /// <param name="right">The right channel.</param>
    /// <returns>The frame.</returns>
    private static byte[] Stereo(int assignment, int bits, long[] left, long[] right)
    {
        var side = new long[BlockSize];
        var mid = new long[BlockSize];
        for (var index = 0; index < BlockSize; index++)
        {
            side[index] = left[index] - right[index];
            mid[index] = (left[index] + right[index]) >> 1;
        }

        return FlacFrameBuilder.Frame(Fields(assignment, bits == Sixteen ? Size16 : Size32), writer =>
        {
            switch (assignment)
            {
                case LeftSide:
                {
                    FlacFrameBuilder.Verbatim(writer, bits, left, 0);
                    FlacFrameBuilder.Verbatim(writer, bits + 1, side, 0);
                    break;
                }

                case SideRight:
                {
                    FlacFrameBuilder.Verbatim(writer, bits + 1, side, 0);
                    FlacFrameBuilder.Verbatim(writer, bits, right, 0);
                    break;
                }

                default:
                {
                    FlacFrameBuilder.Verbatim(writer, bits, mid, 0);
                    FlacFrameBuilder.Verbatim(writer, bits + 1, side, 0);
                    break;
                }
            }
        });
    }

    /// <summary>Makes a block of one repeated value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="count">The samples.</param>
    /// <returns>The block, all one value.</returns>
    private static long[] Repeat(long value, int count) => [.. Enumerable.Repeat(value, count)];

    /// <summary>Makes a block of samples that rise and fall in a pattern.</summary>
    /// <param name="step">How much the samples change from one to the next, before the pattern.</param>
    /// <param name="start">The first sample.</param>
    /// <returns>The samples.</returns>
    private static long[] Ramp(int step, int start)
    {
        var samples = new long[BlockSize];
        for (var index = 0; index < BlockSize; index++)
        {
            samples[index] = start + (index * step) + ((index % 0x03) * 0x02);
        }

        return samples;
    }

    /// <summary>Works out the residual of a fixed predictor.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="order">The order of the predictor.</param>
    /// <returns>The residual of the samples after the first order.</returns>
    private static int[] FixedResidual(long[] samples, int order)
    {
        var residual = new int[BlockSize - order];
        for (var index = order; index < BlockSize; index++)
        {
            long prediction = 0;
            for (var tap = 0; tap < order; tap++)
            {
                prediction += FixedWeights[order][tap] * samples[index - 1 - tap];
            }

            residual[index - order] = (int)(samples[index] - prediction);
        }

        return residual;
    }

    /// <summary>Works out the residual of a linear predictor.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="coefficients">The weights.</param>
    /// <param name="shift">The right shift of the sum.</param>
    /// <returns>The residual of the samples after the first order.</returns>
    private static int[] LinearResidual(long[] samples, int[] coefficients, int shift)
    {
        var order = coefficients.Length;
        var residual = new int[BlockSize - order];
        for (var index = order; index < BlockSize; index++)
        {
            long sum = 0;
            for (var tap = 0; tap < order; tap++)
            {
                sum += coefficients[tap] * samples[index - 1 - tap];
            }

            residual[index - order] = (int)(samples[index] - (sum >> shift));
        }

        return residual;
    }

    /// <summary>Checks that decoded sound is the expected whole number samples.</summary>
    /// <param name="decoded">The sound.</param>
    /// <param name="expected">The samples, interleaved.</param>
    /// <param name="bits">The bits of a sample.</param>
    /// <returns>Whether every sample matches.</returns>
    private static bool Matches(PcmBuffer decoded, long[] expected, int bits)
    {
        if (decoded.Count != expected.Length)
        {
            return false;
        }

        var scale = 1D / (1L << (bits - 1));
        for (var index = 0; index < expected.Length; index++)
        {
            if (Math.Abs(decoded.Samples[index] - (expected[index] * scale)) > Tolerance)
            {
                return false;
            }
        }

        return true;
    }
}
