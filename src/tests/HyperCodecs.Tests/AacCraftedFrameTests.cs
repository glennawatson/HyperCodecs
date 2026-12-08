// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Aac;
using static HyperCodecs.Tests.AacDecoding;
using static HyperCodecs.Tests.AacFrames;

namespace HyperCodecs.Tests;

/// <summary>Checks the elements of an AAC frame, and the channel layouts, with hand-written frames.</summary>
public sealed class AacCraftedFrameTests
{
    /// <summary>The channel configuration of one channel.</summary>
    private const int Mono = 1;

    /// <summary>The channel configuration of two channels.</summary>
    private const int Stereo = 2;

    /// <summary>The channel configuration of a centre and a pair.</summary>
    private const int ThreeChannelConfiguration = 3;

    /// <summary>The channels of that configuration.</summary>
    private const int Three = 3;

    /// <summary>The channel configuration of six channels.</summary>
    private const int SixChannelConfiguration = 6;

    /// <summary>The channels of that configuration.</summary>
    private const int Six = 6;

    /// <summary>The channel configuration of eight channels.</summary>
    private const int EightChannelConfiguration = 7;

    /// <summary>The channels of that configuration.</summary>
    private const int Eight = 8;

    /// <summary>The channel configuration of 6.1 sound.</summary>
    private const int SixPointOneConfiguration = 11;

    /// <summary>The channel configuration of 7.1 sound with side and back channels.</summary>
    private const int SevenPointOneConfiguration = 12;

    /// <summary>Seven channels.</summary>
    private const int Seven = 7;

    /// <summary>The channel configuration that gets its channels from the elements.</summary>
    private const int FromElements = 0;

    /// <summary>The channel configuration of the reserved range.</summary>
    private const int Reserved = 14;

    /// <summary>The samples to drop from the start in the test of dropping.</summary>
    private const int Dropped = 100;

    /// <summary>The bytes of the comment of a full program config.</summary>
    private const int CommentBytes = 3;

    /// <summary>The bits of an element id.</summary>
    private const int ElementBits = 3;

    /// <summary>A rate that has no index.</summary>
    private const int OddRate = 12_345;

    /// <summary>The bits of a rate or a channel configuration.</summary>
    private const int NibbleBits = 4;

    /// <summary>The bits of an object type.</summary>
    private const int TypeBits = 5;

    /// <summary>The bits of an explicit rate.</summary>
    private const int ExplicitBits = 24;

    /// <summary>The sample rate index that says the rate follows.</summary>
    private const int ExplicitIndex = 15;

    /// <summary>The noise energy that makes a band sound.</summary>
    private const int LoudNoise = 400;

    /// <summary>Checks that a frame of one silent channel gives a frame of silence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SilentSingle_GivesSilence()
    {
        var sound = Decode(Mono, Mono, Frame(static writer => Single(writer, SingleElement, new())));

        await Assert.That(sound.Count).IsEqualTo(FrameSamples);
        await Assert.That(HasSound(sound)).IsFalse();
    }

    /// <summary>Checks that a band of noise makes sound, and that the sound is the same every time a decoder starts or is reset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NoiseBand_MakesSoundThatResetRepeats()
    {
        var frame = Frame(static writer => Single(writer, SingleElement, Noisy(LoudNoise)));
        using var decoder = Create(Configuration(Rate44100, Mono, 0), Mono);
        var first = new PcmBuffer();
        var second = new PcmBuffer();
        var packet = new MediaPacket();
        frame.CopyTo(packet.Begin(0, frame.Length, 0, 0, true));
        decoder.Decode(packet, first);
        decoder.Reset();
        decoder.Decode(packet, second);

        await Assert.That(HasSound(first)).IsTrue();
        await Assert.That(second.Samples.SequenceEqual(first.Samples)).IsTrue();
    }

    /// <summary>Checks that the samples to drop at the start are dropped from the first frame only.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SamplesToDrop_AreDroppedFromTheFirstFrame()
    {
        var frame = Frame(static writer => Single(writer, SingleElement, new()));
        var sound = Decode(Configuration(Rate44100, Mono, Dropped), Mono, frame, frame);

        await Assert.That(sound.Count).IsEqualTo((FrameSamples - Dropped) + FrameSamples);
    }

    /// <summary>Checks that a low frequency element is decoded like a single channel.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LowFrequencyElement_IsDecoded()
    {
        var sound = Decode(Mono, Mono, Frame(static writer => Single(writer, LowFrequencyElement, new())));
        await Assert.That(sound.Count).IsEqualTo(FrameSamples);
    }

    /// <summary>Checks the channel layouts, which put the coded channels in the order of the output.</summary>
    /// <param name="configuration">The channel configuration.</param>
    /// <param name="channels">The channels the track says.</param>
    /// <param name="pairs">The pairs in the frame.</param>
    /// <param name="singles">The single channels in the frame.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ThreeChannelConfiguration, Three, 1, 1)]
    [Arguments(SixChannelConfiguration, Six, 3, 0)]
    [Arguments(EightChannelConfiguration, Eight, 4, 0)]
    [Arguments(SixPointOneConfiguration, Seven, 2, 3)]
    [Arguments(SevenPointOneConfiguration, Eight, 3, 2)]
    [Arguments(FromElements, Stereo, 1, 0)]
    [Arguments(Reserved, Mono, 0, 1)]
    public async Task Decode_ChannelLayout_GivesEveryChannel(int configuration, int channels, int pairs, int singles)
    {
        var frame = Frame(writer =>
        {
            for (var pair = 0; pair < pairs; pair++)
            {
                Pair(writer, new(), new(), false, 0, []);
            }

            for (var single = 0; single < singles; single++)
            {
                Single(writer, SingleElement, new());
            }
        });

        var sound = Decode(configuration, channels, frame);
        await Assert.That(sound.Count).IsEqualTo(FrameSamples * channels);
    }

    /// <summary>Checks that data stream elements, written aligned or not and of every length class, are skipped.</summary>
    /// <param name="align">Whether the data starts on a byte.</param>
    /// <param name="count">The bytes of data.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 5)]
    [Arguments(true, 5)]
    [Arguments(true, 300)]
    public async Task Decode_DataStream_IsSkipped(bool align, int count)
    {
        var frame = Frame(writer =>
        {
            DataStream(writer, align, count);
            Single(writer, SingleElement, new());
        });

        var sound = Decode(Mono, Mono, frame);
        await Assert.That(sound.Count).IsEqualTo(FrameSamples);
    }

    /// <summary>Checks that fill elements, short and long, are skipped.</summary>
    /// <param name="count">The bytes of fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(5)]
    [Arguments(40)]
    public async Task Decode_Fill_IsSkipped(int count)
    {
        var frame = Frame(writer =>
        {
            Fill(writer, count);
            Single(writer, SingleElement, new());
        });

        var sound = Decode(Mono, Mono, frame);
        await Assert.That(sound.Count).IsEqualTo(FrameSamples);
    }

    /// <summary>Checks that program config elements, with and without their optional fields, are skipped.</summary>
    /// <param name="full">Whether every optional field is there.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_ProgramConfiguration_IsSkipped(bool full)
    {
        var frame = Frame(writer =>
        {
            ProgramConfiguration(writer, new(full ? 1 : 0, full ? 1 : 0, full ? 1 : 0, full ? 1 : 0, [full, full, full], full ? CommentBytes : 0));
            Single(writer, SingleElement, new());
        });

        var sound = Decode(Mono, Mono, frame);
        await Assert.That(sound.Count).IsEqualTo(FrameSamples);
    }

    /// <summary>Checks that a coupling channel element is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CouplingElement_IsRefused()
    {
        var frame = Frame(static writer => writer.Write(CouplingElement, ElementBits));
        await Assert.That(() => Decode(Mono, Mono, frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that more channels than the config names are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MoreChannelsThanTheConfig_IsRefused()
    {
        var frame = Frame(static writer =>
        {
            Single(writer, SingleElement, new());
            Single(writer, SingleElement, new());
        });

        await Assert.That(() => Decode(Mono, Mono, frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a pair does not fit in a config of one channel.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PairInAMonoConfig_IsRefused()
    {
        var frame = Frame(static writer => Pair(writer, new(), new(), false, 0, []));
        await Assert.That(() => Decode(Mono, Mono, frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that fewer channels than the config names are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FewerChannelsThanTheConfig_IsRefused()
    {
        var frame = Frame(static writer => Single(writer, SingleElement, new()));
        await Assert.That(() => Decode(Stereo, Stereo, frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that gain control is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_GainControl_IsRefused()
    {
        var frame = Frame(static writer => Single(writer, SingleElement, new() { GainControl = true }));
        await Assert.That(() => Decode(Mono, Mono, frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that prediction is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Prediction_IsRefused()
    {
        var frame = Frame(static writer => Single(writer, SingleElement, new() { Prediction = true }));
        await Assert.That(() => Decode(Mono, Mono, frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a decoder is not made for a track with too little config.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_ConfigurationWithoutAudioConfig_IsRefused() =>
        await Assert.That(static () => AacDecoder.Create(Track(new byte[2], Mono))).Throws<NotSupportedException>();

    /// <summary>Checks that a decoder is not made when the rate has no index.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_RateWithoutAnIndex_IsRefused()
    {
        var writer = new FlacBitWriter();
        writer.WriteBytes(new byte[sizeof(int)]);
        writer.Write(Stereo, TypeBits);
        writer.Write(ExplicitIndex, NibbleBits);
        writer.Write(OddRate, ExplicitBits);
        writer.Write(Stereo, NibbleBits);
        writer.Write(0, ElementBits);
        writer.Align();
        var configuration = writer.ToArray();

        await Assert.That(() => AacDecoder.Create(Track(configuration, Mono))).Throws<NotSupportedException>();
        await Assert.That(AudioDecoders.Create(Track(configuration, Mono))).IsNull();
    }

    /// <summary>Checks that a decoder is not made when neither the config nor the track names a channel.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_NoChannels_IsRefused()
    {
        var configuration = Configuration(Rate44100, FromElements, 0);
        await Assert.That(() => AacDecoder.Create(Track(configuration, 0))).Throws<NotSupportedException>();
    }

    /// <summary>Makes a channel of one band of noise.</summary>
    /// <param name="energy">The energy of the noise.</param>
    /// <returns>The channel.</returns>
    private static AacChannelStream Noisy(int energy) => new() { MaximumBands = 1, Sections = [[new(Noise, 1)]], NoiseStart = energy };
}
