// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Opus;

namespace HyperCodecs.Tests;

/// <summary>Tests that Opus identification headers are read when they are whole and consistent, and that the decoder uses their gain.</summary>
public sealed class OpusHeadTests
{
    /// <summary>The offset of the pre-skip in the header.</summary>
    private const int PreSkipAt = 10;

    /// <summary>The offset of the output gain in the header.</summary>
    private const int GainAt = 16;

    /// <summary>The bytes before the channel mapping table.</summary>
    private const int TableAt = 21;

    /// <summary>The channels of the surround layout the mapped tests use.</summary>
    private const int SurroundChannels = 6;

    /// <summary>The streams of the surround layout.</summary>
    private const int SurroundStreams = 4;

    /// <summary>The coupled streams of the surround layout.</summary>
    private const int SurroundCoupled = 2;

    /// <summary>The output gain, in 1/256 of a decibel, that halves the amplitude to within a few percent.</summary>
    private const short HalvingGain = -1_541;

    /// <summary>The pre-skip the headers carry.</summary>
    private const int PreSkip = 312;

    /// <summary>The largest relative difference between a halved sample and half of the original.</summary>
    private const float HalvingTolerance = 0.005F;

    /// <summary>The ratio of a sound with its amplitude halved to the original.</summary>
    private const float HalvedRatio = 0.5F;

    /// <summary>The number of samples in the middle of the sound that are compared.</summary>
    private const int Compared = 20_000;

    /// <summary>The offset into the decoded sound at which the comparison starts.</summary>
    private const int ComparedFrom = 5_000;

    /// <summary>The smallest sample worth comparing by ratio.</summary>
    private const float SmallestSample = 0.01F;

    /// <summary>Checks that a header the reader must refuse is refused.</summary>
    /// <param name="kind">The way the header is wrong.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(HeadFault.NoChannels)]
    [Arguments(HeadFault.WrongMajorVersion)]
    [Arguments(HeadFault.PlainSurround)]
    [Arguments(HeadFault.MappingTableCutShort)]
    [Arguments(HeadFault.NoStreams)]
    [Arguments(HeadFault.MoreCoupledThanStreams)]
    [Arguments(HeadFault.MappingToAMissingChannel)]
    public async Task TryRead_Fault_IsRefused(HeadFault kind) => await Assert.That(OpusHead.TryRead(Build(kind), out _)).IsFalse();

    /// <summary>Checks that a header with a mapping table is read, with silent channels allowed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_SurroundHeader_IsRead()
    {
        var succeeded = OpusHead.TryRead(Build(HeadFault.None), out var head);

        await Assert.That(succeeded).IsTrue();
        await Assert.That(Required.Value(head).Channels).IsEqualTo(SurroundChannels);
        await Assert.That(head.StreamCount).IsEqualTo(SurroundStreams);
        await Assert.That(head.CoupledCount).IsEqualTo(SurroundCoupled);
        await Assert.That(head.ChannelMapping.Length).IsEqualTo(SurroundChannels);
    }

    /// <summary>Checks that the decoder is not made for a stream of more than two channels and that a damaged header gives no decoder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_SurroundOrDamagedHeader_GivesNoDecoder()
    {
        var surround = new MediaTrack(0, MediaTrackKind.Audio, MediaCodec.Opus, OpusHead.OutputRate, SurroundChannels, 0, 0, 0, Build(HeadFault.None));
        var damaged = surround with { Configuration = Build(HeadFault.NoChannels) };

        await Assert.That(OpusDecoder.Create(surround)).IsNull();
        await Assert.That(OpusDecoder.Create(damaged)).IsNull();
        await Assert.That(static () => OpusDecoder.Create(TestArguments.Null<MediaTrack>())).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that the output gain of the header scales the decoded sound.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HeaderWithOutputGain_ScalesTheSound()
    {
        var plain = DecodeWithGain(0);
        var halved = DecodeWithGain(HalvingGain);

        await Assert.That(halved.Count).IsEqualTo(plain.Count);
        var worst = 0F;
        for (var index = ComparedFrom; index < ComparedFrom + Compared; index++)
        {
            if (Math.Abs(plain.Samples[index]) > SmallestSample)
            {
                worst = Math.Max(worst, Math.Abs((halved.Samples[index] / plain.Samples[index]) - HalvedRatio));
            }
        }

        await Assert.That(worst).IsLessThan(HalvingTolerance);
    }

    /// <summary>Checks that null arguments to the decoder are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NullArguments_Throw()
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", "silk-mono-wb-20ms.opus")));
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[0]));

        await Assert.That(() => decoder.Decode(TestArguments.Null<MediaPacket>(), new())).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Decode(new(), TestArguments.Null<PcmBuffer>())).Throws<ArgumentNullException>();
    }

    /// <summary>Builds a header with a fault.</summary>
    /// <param name="kind">The fault, or none for a good surround header.</param>
    /// <returns>The header packet.</returns>
    private static byte[] Build(HeadFault kind)
    {
        var packet = new byte[TableAt + SurroundChannels];
        "OpusHead"u8.CopyTo(packet);
        packet[8] = 1;
        packet[9] = SurroundChannels;
        BinaryPrimitives.WriteInt16LittleEndian(packet.AsSpan(PreSkipAt), PreSkip);
        packet[18] = 1;
        packet[19] = SurroundStreams;
        packet[20] = SurroundCoupled;
        byte[] mapping = [0, 4, 1, 2, 3, 0xFF];
        mapping.CopyTo(packet, TableAt);
        switch (kind)
        {
            case HeadFault.NoChannels:
            {
                packet[9] = 0;
                break;
            }

            case HeadFault.WrongMajorVersion:
            {
                packet[8] = 0x10;
                break;
            }

            case HeadFault.PlainSurround:
            {
                packet[18] = 0;
                break;
            }

            case HeadFault.MappingTableCutShort:
            {
                return packet[..(TableAt + 1)];
            }

            case HeadFault.NoStreams:
            {
                packet[19] = 0;
                break;
            }

            case HeadFault.MoreCoupledThanStreams:
            {
                packet[20] = SurroundStreams + 1;
                break;
            }

            case HeadFault.MappingToAMissingChannel:
            {
                packet[TableAt] = SurroundStreams + SurroundCoupled;
                break;
            }

            default:
            {
                break;
            }
        }

        return packet;
    }

    /// <summary>Decodes a file whose header has an output gain.</summary>
    /// <param name="gain">The gain in 1/256 of a decibel.</param>
    /// <returns>The sound.</returns>
    private static PcmBuffer DecodeWithGain(short gain)
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", "opus-stereo-music.opus")));
        var header = container.Tracks[0].Configuration.ToArray();
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(GainAt), gain);
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[0] with { Configuration = header }));
        var packet = new MediaPacket();
        var pcm = new PcmBuffer();
        while (container.ReadPacket(packet))
        {
            decoder.Decode(packet, pcm);
        }

        return pcm;
    }
}
