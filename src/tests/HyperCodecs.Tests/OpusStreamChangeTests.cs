// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Tests the decoder when the stream changes channels or mode in the middle, and when packets are random bytes of a hybrid frame.</summary>
public sealed class OpusStreamChangeTests
{
    /// <summary>The packets of each file that are decoded before the stream changes.</summary>
    private const int PacketsBeforeTheChange = 12;

    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O5";

    /// <summary>The random packets tried.</summary>
    private const int Cases = 1_500;

    /// <summary>The shortest random packet.</summary>
    private const int ShortestPacket = 6;

    /// <summary>The longest random packet.</summary>
    private const int LongestPacket = 120;

    /// <summary>The first configuration of the hybrid modes.</summary>
    private const int FirstHybrid = 12;

    /// <summary>The configurations of the hybrid modes.</summary>
    private const int HybridConfigurations = 4;

    /// <summary>The bits the configuration is shifted up in a table of contents byte.</summary>
    private const int ConfigurationShift = 3;

    /// <summary>The stereo bit of a table of contents byte.</summary>
    private const byte StereoBit = 4;

    /// <summary>The file whose header makes the stereo decoder.</summary>
    private const string StereoFile = "opus-stereo-music";

    /// <summary>The lengths of the filled packets.</summary>
    private static readonly int[] FilledLengths = [20, 40, 60, 120];

    /// <summary>Decodes the start of one file and then the start of another in the same decoder, for pairs that change the channels or the mode.</summary>
    /// <param name="first">The first file, without its extension.</param>
    /// <param name="second">The second file, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("silk-mono-in-stereo", "silk-stereo-wb-20ms")]
    [Arguments("silk-stereo-wb-20ms", "silk-mono-wb-20ms")]
    [Arguments("silk-mono-wb-20ms", "silk-stereo-wb-20ms")]
    [Arguments("silk-fec-dual-20ms", "silk-stereo-switch-20ms")]
    [Arguments("silk-stereo-switch-20ms", "silk-fec-dual-20ms")]
    [Arguments("celt-stereo-10ms", "silk-mono-wb-20ms")]
    [Arguments("silk-mono-wb-20ms", "celt-stereo-10ms")]
    [Arguments("hybrid-stereo-20ms", "silk-mono-wb-20ms")]
    [Arguments("silk-mono-wb-20ms", "hybrid-stereo-20ms")]
    [Arguments("hybrid-mono-10ms", "celt-stereo-10ms")]
    [Arguments("celt-stereo-10ms", "hybrid-mono-10ms")]
    public async Task Decode_StreamChange_KeepsDecoding(string first, string second)
    {
        var track = Track(StereoFile);
        using var decoder = Required.Value(AudioDecoders.Create(track));
        var output = new PcmBuffer();
        DecodeStart(decoder, first, output);
        var afterFirst = output.Count;
        DecodeStart(decoder, second, output);

        await Assert.That(afterFirst).IsGreaterThan(0);
        await Assert.That(output.Count).IsGreaterThan(afterFirst);
    }

    /// <summary>Decodes random bytes as hybrid and other frames and expects a clean result or an invalid data error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RandomBytesWithAHybridTableOfContents_DecodesOrIsInvalidData()
    {
        var track = Track(StereoFile);
        var bytes = Gen.Byte.Array[ShortestPacket, LongestPacket];
        Gen.Select(bytes, Gen.Int[0, HybridConfigurations - 1], Gen.Bool, static (data, configuration, stereo) => new RandomPacket(data, configuration, stereo))
            .Sample(packet => TryDecode(track, packet), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(track.Channels).IsGreaterThan(0);
    }

    /// <summary>Decodes hybrid packets that hold each byte value repeated, which sets redundancy flags that real encoders seldom write.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HybridPacketsOfOneByteValue_DecodesOrIsInvalidData()
    {
        var track = Track(StereoFile);
        using var decoder = Required.Value(AudioDecoders.Create(track));
        var media = new MediaPacket();
        var output = new PcmBuffer();
        for (var fill = 0; fill <= byte.MaxValue; fill++)
        {
            foreach (var length in FilledLengths)
            {
                for (var configuration = 0; configuration < HybridConfigurations; configuration++)
                {
                    var data = new byte[length];
                    Array.Fill(data, (byte)fill);
                    data[0] = (byte)((FirstHybrid + configuration) << ConfigurationShift);
                    data.CopyTo(media.Begin(0, data.Length, 0, 0, true));
                    TryDecode(decoder, media, output);
                }
            }
        }

        // A run of zero bytes sets the redundancy flag, and the bytes after it code a redundant frame that is longer than the packet.
        foreach (var length in FilledLengths)
        {
            for (var zeros = 1; zeros < length; zeros++)
            {
                for (var configuration = 0; configuration < HybridConfigurations; configuration++)
                {
                    var data = new byte[length];
                    Array.Fill(data, byte.MaxValue, zeros, length - zeros);
                    data[0] = (byte)((FirstHybrid + configuration) << ConfigurationShift);
                    data.CopyTo(media.Begin(0, data.Length, 0, 0, true));
                    TryDecode(decoder, media, output);
                }
            }
        }

        // A frame of SILK alone that has bytes to spare ends with a redundant frame.
        foreach (var length in FilledLengths)
        {
            for (var configuration = 0; configuration < FirstHybrid; configuration++)
            {
                var data = new byte[length];
                data[0] = (byte)(configuration << ConfigurationShift);
                data.CopyTo(media.Begin(0, data.Length, 0, 0, true));
                TryDecode(decoder, media, output);
            }
        }

        await Assert.That(output.Count).IsGreaterThan(0);
    }

    /// <summary>Decodes a packet; only invalid data may be refused.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="packet">The packet.</param>
    /// <param name="output">Receives the sound.</param>
    private static void TryDecode(AudioDecoder decoder, MediaPacket packet, PcmBuffer output)
    {
        try
        {
            decoder.Decode(packet, output);
        }
        catch (InvalidDataException)
        {
            // Refusing a damaged packet is the contract; any other exception fails the case.
        }
    }

    /// <summary>Decodes a random packet in a new decoder.</summary>
    /// <param name="track">The track the decoder is made for.</param>
    /// <param name="packet">The packet.</param>
    private static void TryDecode(MediaTrack track, RandomPacket packet)
    {
        using var decoder = Required.Value(AudioDecoders.Create(track));
        var data = (byte[])packet.Data.Clone();
        data[0] = (byte)(((FirstHybrid + packet.Configuration) << ConfigurationShift) | (packet.Stereo ? StereoBit : 0));
        var media = new MediaPacket();
        data.CopyTo(media.Begin(0, data.Length, 0, 0, true));
        try
        {
            decoder.Decode(media, new());
        }
        catch (InvalidDataException)
        {
            // Refusing a damaged packet is the contract; any other exception fails the case.
        }
    }

    /// <summary>Gets the track of a file.</summary>
    /// <param name="name">The file name without its extension.</param>
    /// <returns>The track.</returns>
    private static MediaTrack Track(string name)
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.opus")));
        return container.Tracks[0];
    }

    /// <summary>Decodes the first packets of a file.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="name">The file name without its extension.</param>
    /// <param name="output">Receives the sound.</param>
    private static void DecodeStart(AudioDecoder decoder, string name, PcmBuffer output)
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.opus")));
        var packet = new MediaPacket();
        for (var index = 0; index < PacketsBeforeTheChange && container.ReadPacket(packet); index++)
        {
            decoder.Decode(packet, output);
        }
    }

    /// <summary>A random packet to decode.</summary>
    /// <param name="Data">The bytes, whose first is replaced by a table of contents.</param>
    /// <param name="Configuration">The hybrid configuration, 0 to 3.</param>
    /// <param name="Stereo">Whether the packet says it is stereo.</param>
    private sealed record RandomPacket(byte[] Data, int Configuration, bool Stereo);
}
