// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks how the layer III decoder treats a reset, frames that cannot be decoded, and main data that starts before anything it has seen.</summary>
public sealed class Mp3DecoderFaultTests
{
    /// <summary>The packets decoded before and after a reset.</summary>
    private const int Packets = 6;

    /// <summary>The bytes of a frame of MPEG 1 layer III at 128 kbit/s and 44100 Hz without padding.</summary>
    private const int FrameLength = 417;

    /// <summary>The sample rate of the frames.</summary>
    private const int Hertz = 44_100;

    /// <summary>The channels of the frames.</summary>
    private const int Channels = 2;

    /// <summary>The cut that leaves a frame too short.</summary>
    private const int ShortFrame = 100;

    /// <summary>The fault of a header without a sync word.</summary>
    private const int NoSyncWord = 0;

    /// <summary>The fault of a layer II frame.</summary>
    private const int LayerTwo = 1;

    /// <summary>The fault of a layer III frame that is cut short.</summary>
    private const int CutShort = 2;

    /// <summary>A header of zeros.</summary>
    private static readonly byte[] SilentHeader = [0, 0, 0, 0];

    /// <summary>The header of that frame.</summary>
    private static readonly byte[] LayerThreeHeader = [0xFF, 0xFB, 0x90, 0x00];

    /// <summary>The same header with the layer changed to layer II.</summary>
    private static readonly byte[] LayerTwoHeader = [0xFF, 0xFD, 0x90, 0x00];

    /// <summary>The start of the side information, which says the main data starts 511 bytes before this frame.</summary>
    private static readonly byte[] ReachingBack = [0xFF, 0x80];

    /// <summary>Checks that a reset decoder gives the same sound for the same packets, because it forgot its overlap and reservoir.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Reset_ForgetsEarlierFrames()
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stereo-44100-128k.mp3")));
        var packets = ReadPackets(container);
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[0]));
        var output = new PcmBuffer();
        Decode(decoder, packets, output);
        var first = output.Samples.ToArray();

        decoder.Reset();
        output.Clear();
        Decode(decoder, packets, output);
        await Assert.That(output.Samples.SequenceEqual(first)).IsTrue();
    }

    /// <summary>Checks that a frame without a usable layer III header is refused as invalid data.</summary>
    /// <param name="kind">0 for no sync word, 1 for a layer II frame, 2 for a layer III frame that is cut short.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(NoSyncWord)]
    [Arguments(LayerTwo)]
    [Arguments(CutShort)]
    public async Task Decode_UnusableFrame_Throws(int kind)
    {
        using var decoder = Open();
        var packet = Packet(Unusable(kind));
        var output = new PcmBuffer();
        await Assert.That(() => decoder.Decode(packet, output)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that main data that starts before any the decoder has seen comes out as silence.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_MainDataBeforeTheFirstFrame_IsSilent()
    {
        using var decoder = Open();
        var frame = Frame(LayerThreeHeader);
        ReachingBack.CopyTo(frame.AsSpan(LayerThreeHeader.Length));
        var output = new PcmBuffer();
        decoder.Decode(Packet(frame), output);
        await Assert.That(output.Count).IsGreaterThan(0);
        await Assert.That(output.Samples.IndexOfAnyExcept(0F)).IsEqualTo(-1);
    }

    /// <summary>Makes a frame that cannot be decoded.</summary>
    /// <param name="kind">The kind of fault.</param>
    /// <returns>The frame.</returns>
    private static byte[] Unusable(int kind) => kind switch
    {
        NoSyncWord => Frame(SilentHeader),
        LayerTwo => Frame(LayerTwoHeader),
        _ => Frame(LayerThreeHeader)[..ShortFrame],
    };

    /// <summary>Makes a frame that holds a header and zeros.</summary>
    /// <param name="header">The header.</param>
    /// <returns>The frame.</returns>
    private static byte[] Frame(byte[] header)
    {
        var frame = new byte[FrameLength];
        header.CopyTo(frame, 0);
        return frame;
    }

    /// <summary>Wraps a frame as a packet.</summary>
    /// <param name="data">The frame.</param>
    /// <returns>The packet.</returns>
    private static MediaPacket Packet(byte[] data)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        return packet;
    }

    /// <summary>Opens a layer III decoder.</summary>
    /// <returns>The decoder.</returns>
    private static AudioDecoder Open() =>
        Required.Value(AudioDecoders.Create(new(0, MediaTrackKind.Audio, MediaCodec.Mp3, Hertz, Channels, 0, 0, 0, Array.Empty<byte>())));

    /// <summary>Reads the first packets of a file.</summary>
    /// <param name="container">The container.</param>
    /// <returns>Copies of the packets.</returns>
    private static List<MediaPacket> ReadPackets(MediaContainer container)
    {
        var packets = new List<MediaPacket>();
        var packet = new MediaPacket();
        while (packets.Count < Packets && container.ReadPacket(packet))
        {
            packets.Add(Packet(packet.Data.ToArray()));
        }

        return packets;
    }

    /// <summary>Decodes packets in order.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="packets">The packets.</param>
    /// <param name="output">Receives the sound.</param>
    private static void Decode(AudioDecoder decoder, List<MediaPacket> packets, PcmBuffer output)
    {
        foreach (var packet in packets)
        {
            decoder.Decode(packet, output);
        }
    }
}
