// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that Opus frames the decoder is told are lost are made up as sound of the right length that stays within full scale.</summary>
public sealed class OpusConcealmentTests
{
    /// <summary>The first packet that is lost.</summary>
    private const int FirstLost = 3;

    /// <summary>The number of packets lost in a row, long enough for the decoder to fade to comfort noise.</summary>
    private const int LostInARow = 6;

    /// <summary>The packet after the long loss that is lost on its own.</summary>
    private const int SecondLost = 14;

    /// <summary>The largest sample a concealed stream may have; full scale is 1 and a little more is allowed for overshoot.</summary>
    private const float LargestSample = 1.5F;

    /// <summary>Decodes a file with packets lost and checks the sound against the length of the file decoded whole.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("opus-mono-voip")]
    [Arguments("silk-mono-nb-20ms")]
    [Arguments("silk-mono-mb-10ms")]
    [Arguments("silk-mono-wb-20ms")]
    [Arguments("silk-mono-wb-60ms")]
    [Arguments("silk-stereo-wb-20ms")]
    [Arguments("hybrid-mono-10ms")]
    [Arguments("hybrid-stereo-20ms")]
    [Arguments("opus-stereo-lowdelay")]
    [Arguments("opus-stereo-music")]
    [Arguments("celt-stereo-10ms")]
    public async Task Decode_LostPackets_KeepsTheLengthAndStaysInRange(string name)
    {
        var whole = Decode(name, false);
        var concealed = Decode(name, true);

        await Assert.That(concealed.Count).IsEqualTo(whole.Count);
        await Assert.That(AllInRange(concealed.Samples)).IsTrue();
    }

    /// <summary>Checks that a decoder that is reset starts from the state of a new one, apart from the start of the stream it no longer drops.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_AfterDecoding_RepeatsTheSameSound()
    {
        const string name = "silk-mono-wb-20ms";
        using var container = Open(name);
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[0]));
        var packets = ReadPackets(container);
        var first = DecodeWith(decoder, packets, false);
        decoder.Reset();
        var second = DecodeWith(decoder, packets, false);

        // The reset decoder no longer drops the samples the stream starts with, so it gives them in front of the same sound.
        var extra = second.Count - first.Count;
        await Assert.That(extra).IsGreaterThan(0);
        await Assert.That(second.Samples[extra..].SequenceEqual(first.Samples)).IsTrue();
    }

    /// <summary>Checks that a packet that is not well formed is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PacketWithoutAnyBytes_ThrowsInvalidData()
    {
        using var container = Open("silk-mono-wb-20ms");
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[0]));
        var packet = new MediaPacket();
        _ = packet.Begin(0, 0, 0, 0, true);

        await Assert.That(() => decoder.Decode(packet, new())).Throws<InvalidDataException>();
    }

    /// <summary>Gets the path of a test file.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The full path.</returns>
    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.opus");

    /// <summary>Opens a test file.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>The container.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    private static MediaContainer Open(string name) =>
        MediaContainers.Open(PathOf(name)) ?? throw new InvalidDataException($"{name} did not open.");

    /// <summary>Reads the bytes of every packet of a container.</summary>
    /// <param name="container">The container.</param>
    /// <returns>The packets' bytes.</returns>
    private static List<byte[]> ReadPackets(MediaContainer container)
    {
        var packets = new List<byte[]>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            packets.Add(packet.Data.ToArray());
        }

        return packets;
    }

    /// <summary>Decodes a whole file, optionally with some packets reduced to their table of contents byte, which makes them lost.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <param name="lose">Whether to lose packets.</param>
    /// <returns>The sound.</returns>
    private static PcmBuffer Decode(string name, bool lose)
    {
        using var container = Open(name);
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[0]));
        return DecodeWith(decoder, ReadPackets(container), lose);
    }

    /// <summary>Decodes packets with a decoder.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="packets">The packets.</param>
    /// <param name="lose">Whether to lose packets.</param>
    /// <returns>The sound.</returns>
    private static PcmBuffer DecodeWith(AudioDecoder decoder, List<byte[]> packets, bool lose)
    {
        var packet = new MediaPacket();
        var pcm = new PcmBuffer();
        for (var index = 0; index < packets.Count; index++)
        {
            var bytes = packets[index];
            var lost = lose && (index is >= FirstLost and < FirstLost + LostInARow || index == SecondLost);
            var length = lost ? 1 : bytes.Length;
            bytes.AsSpan(0, length).CopyTo(packet.Begin(0, length, 0, 0, true));
            decoder.Decode(packet, pcm);
        }

        return pcm;
    }

    /// <summary>Checks that every sample is a number within a bound.</summary>
    /// <param name="samples">The samples.</param>
    /// <returns>Whether all are in range.</returns>
    private static bool AllInRange(ReadOnlySpan<float> samples)
    {
        foreach (var sample in samples)
        {
            if (!(Math.Abs(sample) <= LargestSample))
            {
                return false;
            }
        }

        return true;
    }
}
