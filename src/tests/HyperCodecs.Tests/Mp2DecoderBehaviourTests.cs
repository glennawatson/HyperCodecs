// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp2;
using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>Checks how the layer 1 and 2 decoder treats frames that are padded, free format, damaged, cut short or not allowed.</summary>
public sealed class Mp2DecoderBehaviourTests
{
    /// <summary>The samples a second of the test frames.</summary>
    private const int SampleRate = 44_100;

    /// <summary>The seed of the test frames.</summary>
    private const int Seed = 2_026;

    /// <summary>The samples for each channel in a layer 2 frame.</summary>
    private const int LayerTwoSamples = 1_152;

    /// <summary>The bytes of a layer 2 frame of 256 kilobits a second at 44.1 kHz, without padding.</summary>
    private const int LayerTwoUnpaddedLength = 835;

    /// <summary>The bytes of a layer 1 frame of 384 kilobits a second at 44.1 kHz, without padding.</summary>
    private const int LayerOneUnpaddedLength = 416;

    /// <summary>The bit rate code of 256 kilobits a second in layer 2 of MPEG 1.</summary>
    private const int LayerTwo256 = 12;

    /// <summary>The bit rate code of 384 kilobits a second in layer 1 of MPEG 1.</summary>
    private const int LayerOne384 = 12;

    /// <summary>The bit rate code of 192 kilobits a second in layer 2 of MPEG 1.</summary>
    private const int LayerTwo192 = 10;

    /// <summary>The bit rate code of 32 kilobits a second in layer 2 of MPEG 1.</summary>
    private const int LayerTwo32 = 1;

    /// <summary>The bit rate code of 192 kilobits a second in layer 1 of MPEG 1.</summary>
    private const int LayerOne192 = 6;

    /// <summary>The channel mode of stereo.</summary>
    private const int Stereo = 0;

    /// <summary>The channel mode of a single channel.</summary>
    private const int Mono = 3;

    /// <summary>The stereo channels of a track.</summary>
    private const int StereoChannels = 2;

    /// <summary>The frames in a test stream.</summary>
    private const int FrameCount = 4;

    /// <summary>The bytes of a header.</summary>
    private const int HeaderLength = 4;

    /// <summary>The bytes of a layer 2 frame of 32 kilobits a second at 44.1 kHz, without padding.</summary>
    private const int LowRateLength = 104;

    /// <summary>The bytes a free format frame is cut to so its bit allocation does not fit.</summary>
    private const int TinyFreeFormatLength = 10;

    /// <summary>The bytes a free format frame is cut to so it is shorter than a header and its check.</summary>
    private const int ShorterThanHeaderLength = 5;

    /// <summary>The bits of an allocation code in layer 1.</summary>
    private const int LayerOneAllocationBits = 4;

    /// <summary>The allocation code of layer 1 that is not allowed.</summary>
    private const uint ForbiddenAllocation = 15;

    /// <summary>The bits of all the allocation codes of table 1 after the first subband's.</summary>
    private const int RestOfAllocationBits = 90;

    /// <summary>The bits of the scale factor selection code and the three scale factors of one subband.</summary>
    private const int ScalefactorFieldBits = 20;

    /// <summary>The bits of the code of a group of three samples with 3 steps.</summary>
    private const int ThreeStepGroupBits = 5;

    /// <summary>The largest value those bits hold, which no three samples with 3 steps make.</summary>
    private const uint ThreeStepGroupInvalid = 31;

    /// <summary>The most bits a field holds.</summary>
    private const int FieldBits = 32;

    /// <summary>The number of layer 2.</summary>
    private const int LayerTwoNumber = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The most two sample values of the same sound may differ by, when one was averaged from two channels.</summary>
    private const float AverageTolerance = 1E-6F;

    /// <summary>Checks that a null track, packet or output is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Arguments_Null_AreRefused()
    {
        using var decoder = Mp2Decoder.Create(Mp2TestDecoding.TrackOf(SampleRate, StereoChannels));
        var packet = new MediaPacket();
        var pcm = new PcmBuffer();

        await Assert.That(static () => Mp2Decoder.Create(TestArguments.Null<MediaTrack>())).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Decode(TestArguments.Null<MediaPacket>(), pcm)).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Decode(packet, TestArguments.Null<PcmBuffer>())).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that a packet that does not start with a header this decoder reads is refused.</summary>
    /// <param name="hexadecimal">The bytes of the packet.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00000000")]
    [Arguments("FFFDF0C0")]
    [Arguments("FFFD9CC0")]
    [Arguments("FFED90C0")]
    [Arguments("FFF990C0")]
    [Arguments("FFFB90C0")]
    [Arguments("FFFD90")]
    public async Task Decode_NotALayerOneOrTwoHeader_IsRefused(string hexadecimal)
    {
        var bytes = Convert.FromHexString(hexadecimal);

        await Assert.That(() => Mp2TestDecoding.Decode([bytes], SampleRate, StereoChannels)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a frame cut short is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FrameCutShort_IsRefused()
    {
        var frame = Mp2TestFrames.Build(LayerTwoSpecification(LayerTwo192, Mono, false, false));

        await Assert.That(() => Mp2TestDecoding.Decode([frame[..^1]], SampleRate, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a free format frame decodes to the same sound as the same frame with its bit rate in the header, with and without padding.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="isPadded">Whether the frame has its padding slot.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(2, false)]
    [Arguments(2, true)]
    [Arguments(1, false)]
    [Arguments(1, true)]
    public async Task Decode_FreeFormatFrame_MatchesTheFrameWithItsBitRate(int layer, bool isPadded)
    {
        var rate = layer == LayerTwoNumber ? LayerTwo256 : LayerOne384;
        var unpadded = layer == LayerTwoNumber ? LayerTwoUnpaddedLength : LayerOneUnpaddedLength;
        var fixedRate = new List<byte[]>();
        var free = new List<byte[]>();
        for (var index = 0; index < FrameCount; index++)
        {
            var specification = new Mp2TestFrameSpecification(layer, MpegVersion.Mpeg1, 0, rate, Stereo, 0, false, isPadded, 0, Seed + index);
            fixedRate.Add(Mp2TestFrames.Build(specification));
            free.Add(Mp2TestFrames.Build(specification with { BitRateIndex = 0 }, unpadded));
        }

        var expected = Mp2TestDecoding.Decode(fixedRate, SampleRate, StereoChannels);
        var decoded = Mp2TestDecoding.Decode(free, SampleRate, StereoChannels);

        await Assert.That(decoded.Samples.SequenceEqual(expected.Samples)).IsTrue();
        await Assert.That(decoded.Count).IsEqualTo(expected.Count);
    }

    /// <summary>Checks that a frame whose check does not match comes out as silence, whether the damage is in the protected bits or the check.</summary>
    /// <param name="damagedIndex">The index of the byte that is damaged.</param>
    /// <param name="layer">The layer.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(4, 2)]
    [Arguments(6, 2)]
    [Arguments(4, 1)]
    [Arguments(7, 1)]
    public async Task Decode_CheckDoesNotMatch_GivesSilence(int damagedIndex, int layer)
    {
        var specification = new Mp2TestFrameSpecification(layer, MpegVersion.Mpeg1, 0, layer == LayerTwoNumber ? LayerTwo256 : LayerOne384, Stereo, 0, true, false, 0, Seed);
        var frame = Mp2TestFrames.Build(specification);
        var intact = Mp2TestDecoding.Decode([frame, frame], SampleRate, StereoChannels);
        frame[damagedIndex] ^= 1;
        var damaged = Mp2TestDecoding.Decode([frame], SampleRate, StereoChannels);

        await Assert.That(intact.Samples.ToArray().Any(static sample => sample != 0F)).IsTrue();
        await Assert.That(damaged.Count).IsEqualTo(damaged.Samples.Length);
        await Assert.That(damaged.Samples.ToArray().All(static sample => sample == 0F)).IsTrue();
        await Assert.That(damaged.Count).IsGreaterThan(0);
    }

    /// <summary>Checks that a layer 1 frame with the forbidden allocation code is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ForbiddenLayerOneAllocation_IsRefused()
    {
        var specification = new Mp2TestFrameSpecification(1, MpegVersion.Mpeg1, 0, LayerOne192, Mono, 0, false, false, 0, Seed);
        var frame = Mp2TestFrames.Assemble(specification, 0, [new(ForbiddenAllocation, LayerOneAllocationBits)]);

        await Assert.That(() => Mp2TestDecoding.Decode([frame], SampleRate, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a layer 2 group code that no three samples make is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_GroupCodeNoSamplesMake_IsRefused()
    {
        var fields = new List<Mp2TestField> { new(1, LayerOneAllocationBits) };
        AddZeros(fields, RestOfAllocationBits);
        AddZeros(fields, ScalefactorFieldBits);
        fields.Add(new(ThreeStepGroupInvalid, ThreeStepGroupBits));
        var frame = Mp2TestFrames.Assemble(LayerTwoSpecification(LayerTwo192, Mono, false, false), 0, [.. fields]);

        await Assert.That(() => Mp2TestDecoding.Decode([frame], SampleRate, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a frame whose data runs past its end is refused, whether the bit allocation or the samples run past it.</summary>
    /// <param name="inAllocation">Whether the frame is so short that the bit allocation does not fit.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_DataRunsPastTheFrame_IsRefused(bool inAllocation)
    {
        var ones = new List<Mp2TestField>();
        AddOnes(ones, LowRateLength * ByteBits);
        var specification = inAllocation
            ? LayerTwoSpecification(0, Stereo, false, false)
            : LayerTwoSpecification(LayerTwo32, Mono, false, false);
        var frame = Mp2TestFrames.Assemble(specification, inAllocation ? TinyFreeFormatLength : 0, [.. ones]);

        await Assert.That(() => Mp2TestDecoding.Decode([frame], SampleRate, StereoChannels)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a frame shorter than its header and check is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FrameShorterThanHeaderAndCheck_IsRefused()
    {
        var frame = Mp2TestFrames.Assemble(LayerTwoSpecification(0, Stereo, true, false), ShorterThanHeaderLength, []);

        await Assert.That(frame.Length).IsGreaterThanOrEqualTo(HeaderLength);
        await Assert.That(() => Mp2TestDecoding.Decode([frame], SampleRate, StereoChannels)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a reset decoder gives the sound a new decoder does.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_GivesTheSoundOfANewDecoder()
    {
        var frames = Enumerable.Range(0, FrameCount).Select(static index => Mp2TestFrames.Build(LayerTwoSpecification(LayerTwo256, Stereo, false, false) with { Seed = Seed + index })).ToList();
        var expected = Mp2TestDecoding.Decode(frames, SampleRate, StereoChannels);

        using var decoder = Mp2Decoder.Create(Mp2TestDecoding.TrackOf(SampleRate, StereoChannels));
        PcmBuffer first = new();
        Mp2TestDecoding.DecodeWith(decoder, frames, first);
        decoder.Reset();
        var again = new PcmBuffer();
        Mp2TestDecoding.DecodeWith(decoder, frames, again);

        await Assert.That(again.Samples.SequenceEqual(expected.Samples)).IsTrue();
    }

    /// <summary>Checks that a track with more or fewer channels than the frames has the sound copied or averaged to fit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TrackChannelsDifferFromFrame_AdaptsTheSound()
    {
        var mono = Enumerable.Range(0, FrameCount).Select(static index => Mp2TestFrames.Build(LayerTwoSpecification(LayerTwo192, Mono, false, false) with { Seed = Seed + index })).ToList();
        var asMono = Mp2TestDecoding.Decode(mono, SampleRate, 1).Samples.ToArray();
        var asStereo = Mp2TestDecoding.Decode(mono, SampleRate, StereoChannels).Samples.ToArray();
        var stereo = Enumerable.Range(0, FrameCount).Select(static index => Mp2TestFrames.Build(LayerTwoSpecification(LayerTwo256, Stereo, false, false) with { Seed = Seed + index })).ToList();
        var stereoAsStereo = Mp2TestDecoding.Decode(stereo, SampleRate, StereoChannels).Samples.ToArray();
        var stereoAsMono = Mp2TestDecoding.Decode(stereo, SampleRate, 1).Samples.ToArray();

        var duplicated = true;
        var averaged = true;
        for (var index = 0; index < asMono.Length; index++)
        {
            var left = asStereo[index * StereoChannels];
            var right = asStereo[(index * StereoChannels) + 1];
            duplicated &= Math.Abs(left - asMono[index]) < AverageTolerance && Math.Abs(right - asMono[index]) < AverageTolerance;
            var mean = (stereoAsStereo[index * StereoChannels] + stereoAsStereo[(index * StereoChannels) + 1]) / StereoChannels;
            averaged &= Math.Abs(stereoAsMono[index] - mean) < AverageTolerance;
        }

        await Assert.That(asMono.Length).IsEqualTo(FrameCount * LayerTwoSamples);
        await Assert.That(duplicated).IsTrue();
        await Assert.That(averaged).IsTrue();
    }

    /// <summary>Makes the specification of a layer 2 frame of MPEG 1 at 44.1 kHz.</summary>
    /// <param name="bitRateIndex">The bit rate code.</param>
    /// <param name="mode">The channel mode.</param>
    /// <param name="hasCyclicRedundancyCheck">Whether the frame is protected.</param>
    /// <param name="hasPadding">Whether the frame has its padding slot.</param>
    /// <returns>The specification.</returns>
    private static Mp2TestFrameSpecification LayerTwoSpecification(int bitRateIndex, int mode, bool hasCyclicRedundancyCheck, bool hasPadding) =>
        new(LayerTwoNumber, MpegVersion.Mpeg1, 0, bitRateIndex, mode, 0, hasCyclicRedundancyCheck, hasPadding, 0, Seed);

    /// <summary>Adds fields of zero bits.</summary>
    /// <param name="fields">Receives the fields.</param>
    /// <param name="bits">How many zero bits.</param>
    private static void AddZeros(List<Mp2TestField> fields, int bits)
    {
        for (var left = bits; left > 0; left -= FieldBits)
        {
            fields.Add(new(0, Math.Min(left, FieldBits)));
        }
    }

    /// <summary>Adds fields of one bits.</summary>
    /// <param name="fields">Receives the fields.</param>
    /// <param name="bits">How many one bits.</param>
    private static void AddOnes(List<Mp2TestField> fields, int bits)
    {
        for (var left = bits; left > 0; left -= FieldBits)
        {
            var width = Math.Min(left, FieldBits);
            fields.Add(new(uint.MaxValue >> (FieldBits - width), width));
        }
    }
}
