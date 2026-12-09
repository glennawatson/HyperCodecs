// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Aac;

namespace HyperCodecs.Tests;

/// <summary>Checks how the AAC audio config is read: object types, rates, channels and what is not supported.</summary>
public sealed class AacConfigurationTests
{
    /// <summary>The bits of an object type.</summary>
    private const int TypeBits = 5;

    /// <summary>The bits of a sample rate index.</summary>
    private const int RateBits = 4;

    /// <summary>The bits of an explicit rate.</summary>
    private const int ExplicitBits = 24;

    /// <summary>The sample rate index that says the rate follows.</summary>
    private const int ExplicitIndex = 15;

    /// <summary>The sample rate index of 44.1 kHz.</summary>
    private const int Index44100 = 4;

    /// <summary>The object type of low complexity.</summary>
    private const int LowComplexity = 2;

    /// <summary>The object type of the main profile.</summary>
    private const int MainProfile = 1;

    /// <summary>The object type of spectral band replication.</summary>
    private const int BandReplication = 5;

    /// <summary>The object type of parametric stereo.</summary>
    private const int ParametricStereo = 29;

    /// <summary>The object type value that says the type follows.</summary>
    private const int TypeEscape = 31;

    /// <summary>The bits of the extended object type.</summary>
    private const int ExtendedBits = 6;

    /// <summary>The object type of scalable sample rate.</summary>
    private const int ScalableSampleRate = 3;

    /// <summary>The reserved sample rate index.</summary>
    private const int ReservedIndex = 13;

    /// <summary>A rate that has no index.</summary>
    private const int OddRate = 12_345;

    /// <summary>The rate of 44.1 kHz.</summary>
    private const int Hertz = 44_100;

    /// <summary>The bits that follow the channels in a config of low complexity.</summary>
    private const int TailBits = 3;

    /// <summary>The channel configuration of stereo.</summary>
    private const int Stereo = 2;

    /// <summary>The channel configuration of eight channels.</summary>
    private const int EightChannels = 7;

    /// <summary>The channel configuration that names no channels.</summary>
    private const int ReservedChannels = 9;

    /// <summary>A channel configuration past the last the decoder reads.</summary>
    private const int BeyondTheTable = 14;

    /// <summary>The channel configuration of 6.1 sound.</summary>
    private const int SixPointOne = 11;

    /// <summary>The channel configuration of 7.1 sound with side and back channels.</summary>
    private const int SevenPointOne = 12;

    /// <summary>The seven channels of configuration 11.</summary>
    private const int SevenCount = 7;

    /// <summary>The eight channels of configuration 7.</summary>
    private const int EightCount = 8;

    /// <summary>Checks that the explicit rate of a config is turned into its index, and that a rate with no index is kept.</summary>
    /// <param name="rate">The rate.</param>
    /// <param name="index">The expected index.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Hertz, Index44100)]
    [Arguments(OddRate, -1)]
    public async Task Parse_ExplicitRate_GivesTheIndexOrNone(int rate, int index)
    {
        var writer = new FlacBitWriter();
        writer.Write(LowComplexity, TypeBits);
        writer.Write(ExplicitIndex, RateBits);
        writer.Write((ulong)rate, ExplicitBits);
        writer.Write(Stereo, RateBits);
        writer.Write(0, TailBits);
        var parsed = AacConfiguration.Parse(Bytes(writer));

        await Assert.That(parsed.SampleRate).IsEqualTo(rate);
        await Assert.That(parsed.RateIndex).IsEqualTo(index);
        await Assert.That(parsed.Channels).IsEqualTo(Stereo);
    }

    /// <summary>Checks that the main profile is read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_MainProfile_IsRead()
    {
        var parsed = AacConfiguration.Parse(Basic(MainProfile, EightChannels));
        await Assert.That(parsed.Channels).IsEqualTo(EightCount);
    }

    /// <summary>Checks that the 6.1 and 7.1 channel configurations 11 and 12 name seven and eight channels.</summary>
    /// <param name="configuration">The channel configuration.</param>
    /// <param name="channels">The channels it names.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SixPointOne, SevenCount)]
    [Arguments(SevenPointOne, EightCount)]
    public async Task Parse_ExtendedChannelConfigurations_NameTheirChannels(int configuration, int channels)
    {
        var parsed = AacConfiguration.Parse(Basic(LowComplexity, configuration));
        await Assert.That(parsed.Channels).IsEqualTo(channels);
    }

    /// <summary>Checks which coded channel each output channel takes for configurations 11 and 12, from ISO/IEC 14496-3 Table 1.19.</summary>
    /// <param name="configuration">The channel configuration.</param>
    /// <param name="channels">The channels.</param>
    /// <param name="expected">The coded channel of each output channel in WAVE order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SixPointOne, SevenCount, new byte[] { 1, 2, 0, 6, 5, 3, 4 })]
    [Arguments(SevenPointOne, EightCount, new byte[] { 1, 2, 0, 7, 5, 6, 3, 4 })]
    public async Task OrderOf_ExtendedChannelConfigurations_PlacesEveryCodedChannel(int configuration, int channels, byte[] expected) =>
        await Assert.That(AacDecoder.OrderOf(configuration, channels)).IsEquivalentTo(expected);

    /// <summary>Checks that a channel configuration that names no channels gives none.</summary>
    /// <param name="configuration">The channel configuration.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ReservedChannels)]
    [Arguments(BeyondTheTable)]
    public async Task Parse_ReservedChannelConfiguration_GivesNoChannels(int configuration)
    {
        var parsed = AacConfiguration.Parse(Basic(LowComplexity, configuration));
        await Assert.That(parsed.Channels).IsEqualTo(0);
    }

    /// <summary>Checks that a config of band replication or parametric stereo is read through to its core object type.</summary>
    /// <param name="type">The outer object type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(BandReplication)]
    [Arguments(ParametricStereo)]
    public async Task Parse_Extension_ReadsTheCoreType(int type)
    {
        var writer = new FlacBitWriter();
        writer.Write((ulong)type, TypeBits);
        writer.Write(Index44100, RateBits);
        writer.Write(Stereo, RateBits);
        writer.Write(ExplicitIndex, RateBits);
        writer.Write(Hertz, ExplicitBits);
        writer.Write(LowComplexity, TypeBits);
        writer.Write(0, TailBits);
        var parsed = AacConfiguration.Parse(Bytes(writer));

        await Assert.That(parsed.RateIndex).IsEqualTo(Index44100);
    }

    /// <summary>Checks that an object type this decoder does not read is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_UnsupportedObjectType_IsRefused()
    {
        var data = Basic(ScalableSampleRate, Stereo);
        await Assert.That(() => AacConfiguration.Parse(data)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that an extended object type, which is never low complexity, is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_ExtendedObjectType_IsRefused()
    {
        var writer = new FlacBitWriter();
        writer.Write(TypeEscape, TypeBits);
        writer.Write(0, ExtendedBits);
        writer.Write(Index44100, RateBits);
        writer.Write(Stereo, RateBits);
        var data = Bytes(writer);
        await Assert.That(() => AacConfiguration.Parse(data)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a reserved sample rate index is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_ReservedRateIndex_IsRefused()
    {
        var writer = new FlacBitWriter();
        writer.Write(LowComplexity, TypeBits);
        writer.Write(ReservedIndex, RateBits);
        writer.Write(Stereo, RateBits);
        writer.Write(0, TailBits);
        var data = Bytes(writer);
        await Assert.That(() => AacConfiguration.Parse(data)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a config that ends early is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_CutShort_IsRefused()
    {
        var data = Basic(LowComplexity, Stereo)[..1];
        await Assert.That(() => AacConfiguration.Parse(data)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that frames of 960 samples are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Parse_ShortFrameLength_IsRefused()
    {
        var writer = new FlacBitWriter();
        writer.Write(LowComplexity, TypeBits);
        writer.Write(Index44100, RateBits);
        writer.Write(Stereo, RateBits);
        writer.WriteBit(true);
        writer.Write(0, ExtendedBits);
        var data = Bytes(writer);
        await Assert.That(() => AacConfiguration.Parse(data)).Throws<NotSupportedException>();
    }

    /// <summary>Writes the type, the rate of 44.1 kHz, the channel configuration and the rest of a config of low complexity.</summary>
    /// <param name="type">The object type.</param>
    /// <param name="channels">The channel configuration.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Basic(int type, int channels)
    {
        var writer = new FlacBitWriter();
        writer.Write((ulong)type, TypeBits);
        writer.Write(Index44100, RateBits);
        writer.Write((ulong)channels, RateBits);
        writer.Write(0, TailBits);
        return Bytes(writer);
    }

    /// <summary>Pads a config to whole bytes.</summary>
    /// <param name="writer">The writer.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Bytes(FlacBitWriter writer)
    {
        writer.Align();
        return writer.ToArray();
    }
}
