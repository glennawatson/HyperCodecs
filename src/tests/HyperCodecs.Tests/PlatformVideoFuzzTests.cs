// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Exercises random, truncated and bit-flipped input in the byte stream readers and in the hardware decoders that read container packets.</summary>
public sealed class PlatformVideoFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per byte stream property.</summary>
    private const int Cases = 512;

    /// <summary>The number of examples per decoder property, each of which opens a decoder.</summary>
    private const int DecoderCases = 24;

    /// <summary>The most bytes of random data tried.</summary>
    private const int LongestRandomInput = 256;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The longest length field of a packet.</summary>
    private const int LongestLengthSize = 5;

    /// <summary>Checks that random bytes as a byte stream or as length prefixed packets are split without an exception.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void AnnexB_RandomBytes_AreSplitWithoutAnException(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte.Array[0, LongestRandomInput], Gen.Int[0, LongestLengthSize], static (data, lengthSize) => (data, lengthSize))
            .Sample(
                input =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var units = new List<Range>();
                    AnnexB.ListUnits(input.data, units);
                    _ = AnnexB.WriteUnits(input.data, input.lengthSize, new ArrayBufferWriter<byte>());
                    foreach (var codec in new[] { MediaCodec.H264, MediaCodec.H265 })
                    {
                        _ = AnnexB.LengthSize(codec, input.data);
                        _ = AnnexB.WriteParameterSets(codec, input.data, new ArrayBufferWriter<byte>());
                    }
                },
                seed: Seed,
                iter: Cases,
                threads: 1);

    /// <summary>Checks that a clip with one packet damaged only gives whole frames or a format error from the hardware decoders.</summary>
    /// <param name="file">The clip.</param>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    [Arguments(VaTestStreams.H264File)]
    [Arguments(VaTestStreams.H265File)]
    public void Decode_DamagedPacket_GivesWholeFramesOrAFormatError(string file, CancellationToken cancellationToken)
    {
        var track = VaTestStreams.VideoTrack(file);
        var packets = ReadPackets(file);
        using var probe = Create(track);
        if (probe is null)
        {
            Skip.Test("No hardware decoder opens this clip on this system.");
        }

        Gen.Select(Gen.Int[0, packets.Count - 1], Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue], static (index, length, bit) => (index, length, bit))
            .Sample(
                mutation =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    using var decoder = Create(track);
                    if (decoder is null)
                    {
                        return;
                    }

                    DecodeDamaged(decoder, packets, mutation.index, mutation.length, mutation.bit);
                },
                seed: Seed,
                iter: DecoderCases,
                threads: 1);
    }

    /// <summary>Opens the hardware decoder for a track.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The decoder, or <see langword="null"/>.</returns>
    private static VideoDecoder? Create(MediaTrack track) =>
        track.Codec == MediaCodec.H264
            ? VaApiH264Decoder.TryCreate(track, out _)
            : VaApiH265Decoder.TryCreate(track, out _);

    /// <summary>Reads every packet of a clip's video track.</summary>
    /// <param name="file">The clip.</param>
    /// <returns>The packets as bytes with their times and key flags.</returns>
    /// <exception cref="InvalidDataException">The clip did not open.</exception>
    private static List<(byte[] Data, double Time, bool IsKey)> ReadPackets(string file)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", file)) ?? throw new InvalidDataException($"{file} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        var packets = new List<(byte[], double, bool)>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == index)
            {
                packets.Add((packet.Data.ToArray(), packet.Time, packet.IsKey));
            }
        }

        return packets;
    }

    /// <summary>Decodes a clip with one packet cut short and one bit of it flipped.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="packets">The packets of the clip.</param>
    /// <param name="damaged">Which packet to damage.</param>
    /// <param name="length">Where to cut the packet, as any non-negative number.</param>
    /// <param name="bit">Which bit to flip, as any non-negative number.</param>
    private static void DecodeDamaged(VideoDecoder decoder, List<(byte[] Data, double Time, bool IsKey)> packets, int damaged, int length, int bit)
    {
        var frames = new List<VideoFrame>();
        var packet = new MediaPacket();
        try
        {
            for (var index = 0; index < packets.Count; index++)
            {
                var (data, time, isKey) = packets[index];
                if (index == damaged && data.Length > 0)
                {
                    data = data[..(length % (data.Length + 1))];
                    if (data.Length > 0)
                    {
                        data[(bit / ByteBits) % data.Length] ^= (byte)(1 << (bit % ByteBits));
                    }
                }

                data.CopyTo(packet.Begin(0, data.Length, time, 0, isKey));
                decoder.Decode(packet, frames);
            }

            decoder.Flush(frames);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // A format error is the accepted answer for damaged input.
        }
    }
}
