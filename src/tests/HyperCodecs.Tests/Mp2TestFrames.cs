// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Mp2;
using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>
/// Builds layer 1 and 2 frames whose coded values are random but allowed, so every allocation table, quantization class, scale factor
/// sharing and joint stereo bound can be tested against another decoder. The writer follows the standard's bit order and is separate
/// from the decoder's reader.
/// </summary>
internal static class Mp2TestFrames
{
    /// <summary>The bits of a layer 1 allocation code.</summary>
    private const int Layer1AllocationBits = 4;

    /// <summary>The allocation codes a layer 1 frame can use: 0 to 14.</summary>
    private const int Layer1AllocationCodes = 15;

    /// <summary>The bits of a scale factor index.</summary>
    private const int ScalefactorBits = 6;

    /// <summary>The loudest scale factor index a test frame uses, so a frame of noise stays below full scale in most subbands.</summary>
    private const int LoudestScalefactor = 12;

    /// <summary>The quietest scale factor index a test frame uses.</summary>
    private const int QuietestScalefactor = 46;

    /// <summary>The bits of a scale factor selection code.</summary>
    private const int SelectionBits = 2;

    /// <summary>The scale factor selection codes.</summary>
    private const int SelectionCodes = 4;

    /// <summary>The selection code whose three parts share one scale factor.</summary>
    private const int SharedAllSelection = 2;

    /// <summary>The bytes of a header.</summary>
    private const int HeaderLength = 4;

    /// <summary>The bytes of a check.</summary>
    private const int CyclicRedundancyCheckLength = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The room a frame is first written into: more than any frame, and a few bytes more for the writer's whole word stores.</summary>
    private const int ScratchLength = 16_384;

    /// <summary>The seed of the cyclic redundancy check register: all ones.</summary>
    private const int CyclicRedundancyCheckSeed = 0xFFFF;

    /// <summary>The polynomial of the check, without its top bit.</summary>
    private const int CyclicRedundancyCheckPolynomial = 0x8005;

    /// <summary>The top bit of the check register.</summary>
    private const int CyclicRedundancyCheckTopBit = 0x8000;

    /// <summary>The first sync byte.</summary>
    private const byte SyncFirst = 0xFF;

    /// <summary>The top three bits of the second byte.</summary>
    private const int SyncSecond = 0xE0;

    /// <summary>The version code of MPEG 1.</summary>
    private const int Mpeg1Code = 3;

    /// <summary>The version code of MPEG 2.</summary>
    private const int Mpeg2Code = 2;

    /// <summary>The number the layer is taken from to give its code.</summary>
    private const int LayerBase = 4;

    /// <summary>The shift of the version code.</summary>
    private const int VersionShift = 3;

    /// <summary>The shift of the layer code.</summary>
    private const int LayerShift = 1;

    /// <summary>The shift of the bit rate code.</summary>
    private const int BitRateShift = 4;

    /// <summary>The shift of the sample rate code.</summary>
    private const int RateShift = 2;

    /// <summary>The shift of the padding flag.</summary>
    private const int PaddingShift = 1;

    /// <summary>The shift of the channel mode.</summary>
    private const int ChannelModeShift = 6;

    /// <summary>The shift of the mode extension.</summary>
    private const int ModeExtensionShift = 4;

    /// <summary>The kilobits of the bit rate in a header's unit.</summary>
    private const int Kilo = 1_000;

    /// <summary>Builds a frame.</summary>
    /// <param name="specification">What the frame is like.</param>
    /// <returns>The frame, from its header to its last byte.</returns>
    internal static byte[] Build(in Mp2TestFrameSpecification specification) => Build(specification, 0);

    /// <summary>Builds a frame of a given length, which a free format frame needs because its header does not say.</summary>
    /// <param name="specification">What the frame is like.</param>
    /// <param name="unpaddedLength">The bytes of a free format frame without padding, or 0 for any other bit rate.</param>
    /// <returns>The frame, from its header to its last byte.</returns>
    /// <exception cref="InvalidOperationException">The specification does not make a header.</exception>
    internal static byte[] Build(in Mp2TestFrameSpecification specification, int unpaddedLength)
    {
        var headerBytes = HeaderBytes(specification);
        if (!Mp3FrameHeader.TryParseFreeFormat(headerBytes, out var header))
        {
            throw new InvalidOperationException("The specification does not make a frame header.");
        }

        if (header.IsFreeFormat)
        {
            header = Mp3FreeFormat.WithLength(header, unpaddedLength);
        }

        var frame = new byte[header.FrameLength];
        headerBytes.CopyTo(frame, 0);
        var random = new SeededRandom(specification.Seed);
        var plan = Plan(header, Mp2Tables.Kilobits(header, frame.Length), random);
        var sampleSeed = random.Next(int.MaxValue);
        var bodyStart = HeaderLength + (specification.HasCyclicRedundancyCheck ? CyclicRedundancyCheckLength : 0);
        var capacity = (long)(frame.Length - bodyStart) * ByteBits;
        var scratch = new byte[ScratchLength];
        var written = Write(plan, header, scratch, sampleSeed);
        while (written.Total > capacity && plan.ReduceLargest())
        {
            written = Write(plan, header, scratch, sampleSeed);
        }

        scratch.AsSpan(0, frame.Length - bodyStart).CopyTo(frame.AsSpan(bodyStart));
        if (specification.HasCyclicRedundancyCheck)
        {
            var cyclicRedundancyCheck = CyclicRedundancyCheck(headerBytes, frame.AsSpan(bodyStart), written.Protected);
            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(HeaderLength), cyclicRedundancyCheck);
        }

        return frame;
    }

    /// <summary>Builds a frame from values written by hand, which a test uses to make a frame that is not allowed.</summary>
    /// <param name="specification">What the frame is like.</param>
    /// <param name="unpaddedLength">The bytes of a free format frame without padding, or 0 for any other bit rate.</param>
    /// <param name="fields">The coded values, written after the header and check; the rest of the frame is zero.</param>
    /// <returns>The frame, from its header to its last byte, with its check left zero.</returns>
    /// <exception cref="InvalidOperationException">The specification does not make a header.</exception>
    internal static byte[] Assemble(in Mp2TestFrameSpecification specification, int unpaddedLength, ReadOnlySpan<Mp2TestField> fields)
    {
        var headerBytes = HeaderBytes(specification);
        if (!Mp3FrameHeader.TryParseFreeFormat(headerBytes, out var header))
        {
            throw new InvalidOperationException("The specification does not make a frame header.");
        }

        var length = header.IsFreeFormat ? Mp3FreeFormat.WithLength(header, unpaddedLength).FrameLength : header.FrameLength;
        var frame = new byte[length];
        headerBytes.CopyTo(frame, 0);
        var scratch = new byte[ScratchLength];
        var sink = new Mp2TestBitSink(scratch);
        foreach (var field in fields)
        {
            sink.Write(field.Value, field.Bits);
        }

        sink.Complete();
        var bodyStart = HeaderLength + (specification.HasCyclicRedundancyCheck ? CyclicRedundancyCheckLength : 0);
        scratch.AsSpan(0, Math.Max(0, length - bodyStart)).CopyTo(frame.AsSpan(Math.Min(bodyStart, length)));
        return frame;
    }

    /// <summary>Makes the four header bytes.</summary>
    /// <param name="specification">What the frame is like.</param>
    /// <returns>The header.</returns>
    private static byte[] HeaderBytes(in Mp2TestFrameSpecification specification)
    {
        var versionCode = specification.Version switch
        {
            MpegVersion.Mpeg1 => Mpeg1Code,
            MpegVersion.Mpeg2 => Mpeg2Code,
            _ => 0,
        };

        return
        [
            SyncFirst,
            (byte)(SyncSecond | (versionCode << VersionShift) | ((LayerBase - specification.Layer) << LayerShift) | (specification.HasCyclicRedundancyCheck ? 0 : 1)),
            (byte)((specification.BitRateIndex << BitRateShift) | (specification.SampleRateIndex << RateShift) | ((specification.HasPadding ? 1 : 0) << PaddingShift)),
            (byte)((specification.ChannelMode << ChannelModeShift) | (specification.ModeExtension << ModeExtensionShift) | specification.Emphasis),
        ];
    }

    /// <summary>Chooses how a frame is quantized.</summary>
    /// <param name="header">The frame header.</param>
    /// <param name="kilobits">The kilobits a second of the frame.</param>
    /// <param name="random">The source of the choices.</param>
    /// <returns>The plan.</returns>
    private static Mp2TestFramePlan Plan(in Mp3FrameHeader header, int kilobits, SeededRandom random)
    {
        var channels = header.Channels;
        var isLayer1 = header.Layer == Mp3FrameHeader.Layer1;
        var table = isLayer1 ? 0 : Mp2Tables.SelectTable(kilobits, channels, header.SampleRate, header.Version != MpegVersion.Mpeg1);
        var limit = isLayer1 ? Mp2Tables.Subbands : Mp2Tables.SubbandLimits[table];
        var plan = new Mp2TestFramePlan(channels, table, limit, Mp2Tables.BoundOf(header, limit));
        for (var subband = 0; subband < limit; subband++)
        {
            var codes = isLayer1 ? Layer1AllocationCodes : 1 << Mp2Tables.AllocationBits.Span[(table * Mp2Tables.Subbands) + subband];
            ChooseSubband(plan, subband, codes, random);
        }

        return plan;
    }

    /// <summary>Chooses the allocation and scale factors of one subband of every channel.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="subband">The subband.</param>
    /// <param name="codes">The allocation codes the subband can use.</param>
    /// <param name="random">The source of the choices.</param>
    private static void ChooseSubband(Mp2TestFramePlan plan, int subband, int codes, SeededRandom random)
    {
        for (var channel = 0; channel < plan.Channels; channel++)
        {
            var index = (channel * Mp2TestFramePlan.Subbands) + subband;
            plan.Allocation[index] = subband >= plan.Bound && channel > 0 ? plan.Allocation[subband] : random.Next(codes);
            plan.Selection[index] = random.Next(SelectionCodes);
            for (var part = 0; part < Mp2TestFramePlan.Parts; part++)
            {
                plan.Scalefactors[(index * Mp2TestFramePlan.Parts) + part] = random.Next(LoudestScalefactor, QuietestScalefactor);
            }
        }
    }

    /// <summary>Writes the body of a frame.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="header">The frame header.</param>
    /// <param name="scratch">Room for the body.</param>
    /// <param name="sampleSeed">The seed of the sample codes.</param>
    /// <returns>The bits the body takes and the bits the check covers.</returns>
    private static Mp2TestWrittenBits Write(Mp2TestFramePlan plan, in Mp3FrameHeader header, Span<byte> scratch, int sampleSeed)
    {
        scratch.Clear();
        var sink = new Mp2TestBitSink(scratch);
        var random = new SeededRandom(sampleSeed);
        var isLayer1 = header.Layer == Mp3FrameHeader.Layer1;
        WriteAllocation(ref sink, plan, isLayer1);
        if (!isLayer1)
        {
            WriteSelection(ref sink, plan);
        }

        var protectedBits = sink.Count;
        WriteScalefactors(ref sink, plan, isLayer1);
        if (isLayer1)
        {
            WriteLayer1Samples(ref sink, plan, random);
        }
        else
        {
            WriteLayer2Samples(ref sink, plan, random);
        }

        var total = sink.Count;
        sink.Complete();
        return new(total, protectedBits);
    }

    /// <summary>Writes the allocation codes.</summary>
    /// <param name="sink">The bits.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="isLayer1">Whether the frame is layer 1.</param>
    private static void WriteAllocation(ref Mp2TestBitSink sink, Mp2TestFramePlan plan, bool isLayer1)
    {
        for (var subband = 0; subband < plan.SubbandLimit; subband++)
        {
            var bits = isLayer1 ? Layer1AllocationBits : Mp2Tables.AllocationBits.Span[(plan.Table * Mp2Tables.Subbands) + subband];
            var channels = subband < plan.Bound ? plan.Channels : 1;
            for (var channel = 0; channel < channels; channel++)
            {
                sink.Write((uint)plan.Allocation[(channel * Mp2TestFramePlan.Subbands) + subband], bits);
            }
        }
    }

    /// <summary>Writes the scale factor selection codes of a layer 2 frame.</summary>
    /// <param name="sink">The bits.</param>
    /// <param name="plan">The plan.</param>
    private static void WriteSelection(ref Mp2TestBitSink sink, Mp2TestFramePlan plan)
    {
        for (var subband = 0; subband < plan.SubbandLimit; subband++)
        {
            for (var channel = 0; channel < plan.Channels; channel++)
            {
                var index = (channel * Mp2TestFramePlan.Subbands) + subband;
                if (plan.Allocation[index] != 0)
                {
                    sink.Write((uint)plan.Selection[index], SelectionBits);
                }
            }
        }
    }

    /// <summary>Writes the scale factors.</summary>
    /// <param name="sink">The bits.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="isLayer1">Whether the frame is layer 1.</param>
    private static void WriteScalefactors(ref Mp2TestBitSink sink, Mp2TestFramePlan plan, bool isLayer1)
    {
        for (var subband = 0; subband < plan.SubbandLimit; subband++)
        {
            for (var channel = 0; channel < plan.Channels; channel++)
            {
                var index = (channel * Mp2TestFramePlan.Subbands) + subband;
                if (plan.Allocation[index] == 0)
                {
                    continue;
                }

                var first = index * Mp2TestFramePlan.Parts;
                var count = isLayer1 ? 1 : ScalefactorCount(plan.Selection[index]);
                for (var part = 0; part < count; part++)
                {
                    sink.Write((uint)plan.Scalefactors[first + part], ScalefactorBits);
                }
            }
        }
    }

    /// <summary>Gets how many scale factors a selection code codes.</summary>
    /// <param name="selection">The selection code.</param>
    /// <returns>Three, two or one.</returns>
    private static int ScalefactorCount(int selection) => selection switch
    {
        0 => Mp2TestFramePlan.Parts,
        SharedAllSelection => 1,
        _ => Mp2TestFramePlan.Parts - 1,
    };

    /// <summary>Writes the samples of a layer 1 frame.</summary>
    /// <param name="sink">The bits.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="random">The source of the sample codes.</param>
    private static void WriteLayer1Samples(ref Mp2TestBitSink sink, Mp2TestFramePlan plan, SeededRandom random)
    {
        for (var step = 0; step < Mp2Tables.Layer1Steps; step++)
        {
            for (var subband = 0; subband < Mp2TestFramePlan.Subbands; subband++)
            {
                var channels = subband < plan.Bound ? plan.Channels : 1;
                for (var channel = 0; channel < channels; channel++)
                {
                    var allocation = plan.Allocation[(channel * Mp2TestFramePlan.Subbands) + subband];
                    if (allocation == 0)
                    {
                        continue;
                    }

                    var bits = allocation + 1;
                    sink.Write((uint)random.Next((1 << bits) - 1), bits);
                }
            }
        }
    }

    /// <summary>Writes the samples of a layer 2 frame.</summary>
    /// <param name="sink">The bits.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="random">The source of the sample codes.</param>
    private static void WriteLayer2Samples(ref Mp2TestBitSink sink, Mp2TestFramePlan plan, SeededRandom random)
    {
        for (var group = 0; group < Mp2Tables.Parts * (Mp2Tables.PartSteps / Mp2Tables.GroupSteps); group++)
        {
            for (var subband = 0; subband < plan.SubbandLimit; subband++)
            {
                var channels = subband < plan.Bound ? plan.Channels : 1;
                for (var channel = 0; channel < channels; channel++)
                {
                    WriteGroup(ref sink, plan, (channel * Mp2TestFramePlan.Subbands) + subband, subband, random);
                }
            }
        }
    }

    /// <summary>Writes the three samples of one subband of one channel.</summary>
    /// <param name="sink">The bits.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="index">The index of the subband of the channel.</param>
    /// <param name="subband">The subband.</param>
    /// <param name="random">The source of the sample codes.</param>
    private static void WriteGroup(ref Mp2TestBitSink sink, Mp2TestFramePlan plan, int index, int subband, SeededRandom random)
    {
        var allocation = plan.Allocation[index];
        if (allocation == 0)
        {
            return;
        }

        var quantizationClass = Mp2Tables.AllocationClasses.Span[(((plan.Table * Mp2Tables.Subbands) + subband) * Mp2Tables.AllocationValues) + allocation];
        var steps = Mp2Tables.ClassSteps[quantizationClass];
        var bits = Mp2Tables.ClassBits[quantizationClass];
        if (!Mp2Tables.IsGrouped(quantizationClass))
        {
            for (var sample = 0; sample < Mp2Tables.GroupSteps; sample++)
            {
                sink.Write((uint)random.Next(steps), bits);
            }

            return;
        }

        var first = random.Next(steps);
        var second = random.Next(steps);
        var third = random.Next(steps);
        sink.Write((uint)(first + (steps * (second + (steps * third)))), bits);
    }

    /// <summary>Works out the check of a frame one bit at a time.</summary>
    /// <param name="headerBytes">The header.</param>
    /// <param name="body">The bytes after the check.</param>
    /// <param name="protectedBits">The bits of the body the check covers.</param>
    /// <returns>The check.</returns>
    private static ushort CyclicRedundancyCheck(byte[] headerBytes, ReadOnlySpan<byte> body, long protectedBits)
    {
        var register = CyclicRedundancyCheckSeed;
        register = Feed(register, headerBytes[2], ByteBits);
        register = Feed(register, headerBytes[3], ByteBits);
        for (var index = 0; protectedBits > 0; index++)
        {
            var bits = (int)Math.Min(ByteBits, protectedBits);
            register = Feed(register, body[index], bits);
            protectedBits -= bits;
        }

        return (ushort)register;
    }

    /// <summary>Feeds the top bits of a byte to the check register.</summary>
    /// <param name="register">The register.</param>
    /// <param name="value">The byte.</param>
    /// <param name="bits">How many bits, from the top.</param>
    /// <returns>The new register.</returns>
    private static int Feed(int register, byte value, int bits)
    {
        for (var index = 0; index < bits; index++)
        {
            var feedback = (((register & CyclicRedundancyCheckTopBit) != 0) ? 1 : 0) ^ ((value >> (ByteBits - 1 - index)) & 1);
            register = (register << 1) & CyclicRedundancyCheckSeed;
            if (feedback != 0)
            {
                register ^= CyclicRedundancyCheckPolynomial;
            }
        }

        return register;
    }
}
