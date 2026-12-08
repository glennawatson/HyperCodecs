// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>
/// Feeds the Opus decoder packets from many different streams in a random order, some of them changed, cut short or lost, and checks
/// that it decodes them or refuses them as invalid data and never fails in another way. Mixing streams makes the decoder change mode,
/// bandwidth and channel count between packets, which no single encoder output does.
/// </summary>
public sealed class OpusFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O5";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 400;

    /// <summary>The most packets in a case.</summary>
    private const int MostPackets = 14;

    /// <summary>The kinds of change a packet may have.</summary>
    private const int ChangeKinds = 4;

    /// <summary>The largest packet in bytes, which bounds the position of a change.</summary>
    private const int LargestPacket = 1_275;

    /// <summary>The packets of each file that are kept: enough to reach past the first quiet start of a stream.</summary>
    private const int PacketsPerFile = 120;

    /// <summary>The file whose header makes the mono decoders.</summary>
    private const string MonoFile = "opus-mono-voip";

    /// <summary>The file whose header makes the stereo decoders.</summary>
    private const string StereoFile = "opus-stereo-music";

    /// <summary>The coding configurations a table of contents byte names.</summary>
    private const int Configurations = 32;

    /// <summary>The bits the configuration is shifted up in a table of contents byte.</summary>
    private const int ConfigurationShift = 3;

    /// <summary>The first packet of each file that is kept.</summary>
    private const int FirstKeptPacket = 0;

    /// <summary>The files whose packets are mixed.</summary>
    private static readonly string[] Files =
    [
        MonoFile,
        "silk-mono-nb-20ms",
        "silk-mono-mb-10ms",
        "silk-mono-wb-60ms",
        "silk-stereo-wb-20ms",
        "hybrid-mono-10ms",
        "hybrid-stereo-20ms",
        "opus-stereo-lowdelay",
        StereoFile,
        "celt-stereo-2p5ms",
        "celt-stereo-5ms",
        "celt-stereo-10ms",
        "celt-mono-10ms-narrow",
        "silk-fec-mono-40ms",
        "silk-fec-dual-20ms",
        "silk-stereo-switch-20ms",
        "dtx-mixed-mono",
        "auto-mixed-stereo-20ms",
        "hybrid-mono-in-stereo",
        "celt-stereo-60ms-cbr",
        "silk-stereo-wide-20ms",
        "silk-stereo-switch-10ms",
        "loud-silk-stereo",
        "noise-silk-dual",
        "silk-mono-nb-10ms-voiced",
        "noise-silk-highrate",
    ];

    /// <summary>The stereo bit of a table of contents byte, off and on.</summary>
    private static readonly int[] StereoBits = [0, 4];

    /// <summary>The bytes the filled packets are filled with: the ends of the range, a half, and alternating bits.</summary>
    private static readonly byte[] Fills = [0x00, 0xFF, 0x80, 0x7F, 0x55, 0xAA];

    /// <summary>The lengths of the filled packets: the shortest that is not lost, a short one, a typical one and a long one.</summary>
    private static readonly int[] FilledLengths = [2, 10, 60, 300];

    /// <summary>The changes a packet may have.</summary>
    private enum PacketChange
    {
        /// <summary>The packet is left as it is.</summary>
        None = 0,

        /// <summary>One byte is changed.</summary>
        OneByte = 1,

        /// <summary>The packet is cut short.</summary>
        CutShort = 2,

        /// <summary>The packet is lost, which leaves only its table of contents byte.</summary>
        Lost = 3,
    }

    /// <summary>Mixes packets of different streams and changes some, in a decoder of one or two channels.</summary>
    /// <param name="channels">The channels of the decoder.</param>
    /// <returns>A task that completes after the cases have run.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Decode_MixedAndDamagedPackets_DecodesOrIsInvalidData(int channels)
    {
        var pool = LoadPackets();
        var step = Gen.Select(
            Gen.Int[0, pool.Count - 1],
            Gen.Int[0, ChangeKinds - 1],
            Gen.Int[0, LargestPacket - 1],
            Gen.Byte,
            static (packet, kind, position, value) => new OpusFuzzStep(packet, (PacketChange)kind, position, value));
        var header = HeaderOf(channels == 1 ? MonoFile : StereoFile);
        step.Array[1, MostPackets].Sample(steps => Run(header, pool, steps), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(pool.Count).IsGreaterThan(0);
    }

    /// <summary>Decodes every packet of every file unchanged, in a decoder of each channel count, which mixes bandwidths and layouts that no stream has.</summary>
    /// <param name="channels">The channels of the decoder.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Decode_EveryFileInOneDecoder_DecodesToTheEnd(int channels)
    {
        var pool = LoadPackets();
        var header = HeaderOf(channels == 1 ? MonoFile : StereoFile);
        var decoder = Required.Value(AudioDecoders.Create(header));
        var output = new PcmBuffer();
        var packet = new MediaPacket();
        foreach (var bytes in pool)
        {
            bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 0, true));
            decoder.Decode(packet, output);
        }

        await Assert.That(output.Count).IsGreaterThan(0);
        decoder.Dispose();
    }

    /// <summary>
    /// Decodes packets that hold one byte value repeated, for every coding configuration, mono and stereo and each length, in one decoder.
    /// A range decoder reads the same extreme symbol from such data over and over, which reaches the large values real sound seldom does.
    /// </summary>
    /// <param name="channels">The channels of the decoder.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Decode_FilledPackets_DecodesOrIsInvalidData(int channels)
    {
        var header = HeaderOf(channels == 1 ? MonoFile : StereoFile);
        foreach (var fill in Fills)
        {
            using var decoder = Required.Value(AudioDecoders.Create(header));
            var packet = new MediaPacket();
            var output = new PcmBuffer();
            for (var configuration = 0; configuration < Configurations; configuration++)
            {
                foreach (var length in FilledLengths)
                {
                    foreach (var stereoBit in StereoBits)
                    {
                        var bytes = new byte[length];
                        Array.Fill(bytes, fill);
                        bytes[0] = (byte)((configuration << ConfigurationShift) | stereoBit);
                        bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 0, true));
                        TryDecode(decoder, packet, output);
                    }
                }
            }
        }

        await Assert.That(Fills.Length).IsGreaterThan(0);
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

    /// <summary>Reads the first packets of the files.</summary>
    /// <returns>The packets' bytes.</returns>
    private static List<byte[]> LoadPackets()
    {
        var pool = new List<byte[]>();
        foreach (var file in Files)
        {
            using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{file}.opus")));
            var packet = new MediaPacket();
            for (var index = 0; index < FirstKeptPacket + PacketsPerFile && container.ReadPacket(packet); index++)
            {
                pool.Add(packet.Data.ToArray());
            }
        }

        return pool;
    }

    /// <summary>Gets the track of a file, which has the header a decoder is made from.</summary>
    /// <param name="file">The file name without its extension.</param>
    /// <returns>The track.</returns>
    private static MediaTrack HeaderOf(string file)
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{file}.opus")));
        return container.Tracks[0];
    }

    /// <summary>Decodes the packets of a case with a new decoder; only invalid data may be refused.</summary>
    /// <param name="track">The track the decoder is made for.</param>
    /// <param name="pool">The packets to pick from.</param>
    /// <param name="steps">The case.</param>
    private static void Run(MediaTrack track, List<byte[]> pool, OpusFuzzStep[] steps)
    {
        using var decoder = Required.Value(AudioDecoders.Create(track));
        var packet = new MediaPacket();
        var output = new PcmBuffer();
        foreach (var step in steps)
        {
            var bytes = Change(pool[step.Packet], step);
            bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 0, true));
            TryDecode(decoder, packet, output);
        }
    }

    /// <summary>Applies the change of a step to a copy of a packet.</summary>
    /// <param name="original">The packet.</param>
    /// <param name="step">The step.</param>
    /// <returns>The changed packet.</returns>
    private static byte[] Change(byte[] original, OpusFuzzStep step)
    {
        switch (step.Kind)
        {
            case PacketChange.OneByte:
            {
                var copy = (byte[])original.Clone();
                copy[step.Position % copy.Length] = step.Value;
                return copy;
            }

            case PacketChange.CutShort:
            {
                return original.AsSpan(0, step.Position % original.Length).ToArray();
            }

            case PacketChange.Lost:
            {
                return original.AsSpan(0, Math.Min(1, original.Length)).ToArray();
            }

            default:
            {
                return original;
            }
        }
    }

    /// <summary>One packet of a case.</summary>
    /// <param name="Packet">The index of the packet in the pool.</param>
    /// <param name="Kind">The change.</param>
    /// <param name="Position">The position of the change, or the length kept.</param>
    /// <param name="Value">The new byte value.</param>
    private sealed record OpusFuzzStep(int Packet, PacketChange Kind, int Position, byte Value);
}
