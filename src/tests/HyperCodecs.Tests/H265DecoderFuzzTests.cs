// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Exercises truncated and bit-flipped H.265 packets and parameter sets.</summary>
public sealed class H265DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 512;

    /// <summary>The fixture whose packets are damaged.</summary>
    private const string Fixture = "h265-b";

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The most bytes of random data tried as a packet or a parameter set.</summary>
    private const int LongestRandomPacket = 96;

    /// <summary>Checks that one damaged packet in a clip only ever gives whole frames or a format error.</summary>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    public void Decode_DamagedPacket_GivesWholeFramesOrAFormatError(CancellationToken cancellationToken)
    {
        var (track, packets) = H265TestStream.Load(Fixture);
        Gen.Select(Gen.Int[0, packets.Count - 1], Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue], static (packet, length, bit) => new Mutation(packet, length, bit))
            .Sample(mutation => CheckClip(track, packets, mutation, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks that random bytes as a packet only ever give whole frames or a format error.</summary>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    public void Decode_RandomPacket_GivesWholeFramesOrAFormatError(CancellationToken cancellationToken)
    {
        var (track, _) = H265TestStream.Load(Fixture);
        Gen.Byte.Array[0, LongestRandomPacket].Sample(
            data => CheckPacket(track, data, cancellationToken),
            seed: Seed,
            iter: Cases,
            threads: 1);
    }

    /// <summary>Checks that a configuration record that is cut or has a bit flipped is refused cleanly or read.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void Create_DamagedConfiguration_IsRefusedCleanly(CancellationToken cancellationToken)
    {
        var (track, _) = H265TestStream.Load(Fixture);
        var configuration = track.Configuration.ToArray();
        Gen.Select(Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue], static (length, bit) => new Mutation(0, length, bit))
            .Sample(mutation => CheckConfiguration(configuration, mutation, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks that the parameter set readers only ever read a set or throw a format error.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    [Test]
    public void ParameterSetReaders_RandomBytes_ReadOrThrowAFormatError(CancellationToken cancellationToken) =>
        Gen.Byte.Array[0, LongestRandomPacket].Sample(
            data => ReadSets(data, cancellationToken),
            seed: Seed,
            iter: Cases,
            threads: 1);

    /// <summary>Reads random bytes as each kind of parameter set.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>Whether each read gave a set or a format error.</returns>
    private static bool ReadSets(byte[] data, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            _ = H265SequenceParameterSetReader.Read(data);
            _ = H265PictureParameterSetReader.Read(data);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // A refused set is an allowed outcome.
        }

        return true;
    }

    /// <summary>Makes a decoder from a damaged configuration record.</summary>
    /// <param name="configuration">The good record.</param>
    /// <param name="mutation">The new length and the bit to flip.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Whether the record was refused with the documented exception or accepted.</returns>
    private static bool CheckConfiguration(byte[] configuration, Mutation mutation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var copy = Damage(configuration, mutation, 0);
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H265, 0, 0, 0, 0, 0, copy);
        try
        {
            using var decoder = H265Decoder.Create(track);
        }
        catch (NotSupportedException)
        {
            // A refused configuration is an allowed outcome.
        }

        _ = H265Decoder.ReorderDepth(track);
        _ = H265Decoder.ReadFirstSequenceParameterSet(track);
        return true;
    }

    /// <summary>Decodes a clip with one packet damaged.</summary>
    /// <param name="track">The track.</param>
    /// <param name="packets">The packets.</param>
    /// <param name="mutation">Which packet to damage, its new length and the bit to flip.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every packet gave whole frames or a format error and nothing else.</returns>
    private static bool CheckClip(MediaTrack track, List<byte[]> packets, Mutation mutation, CancellationToken cancellationToken)
    {
        using var decoder = H265Decoder.Create(track);
        for (var index = 0; index < packets.Count; index++)
        {
            var data = index == mutation.Picture ? Damage(packets[index], mutation, 0) : packets[index];
            if (!DecodeIsWholeOrRejected(decoder, data, index, cancellationToken))
            {
                return false;
            }
        }

        return FlushIsWhole(decoder);
    }

    /// <summary>Decodes one packet of random bytes with a new decoder.</summary>
    /// <param name="track">The track.</param>
    /// <param name="data">The packet data.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the packet gave whole frames or a format error and nothing else.</returns>
    private static bool CheckPacket(MediaTrack track, byte[] data, CancellationToken cancellationToken)
    {
        using var decoder = H265Decoder.Create(track);
        return DecodeIsWholeOrRejected(decoder, data, 0, cancellationToken) && FlushIsWhole(decoder);
    }

    /// <summary>Decodes a packet and checks the outcome.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="data">The packet.</param>
    /// <param name="time">The presentation index.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every frame is whole, or the packet gave a format error with no frame.</returns>
    private static bool DecodeIsWholeOrRejected(H265Decoder decoder, byte[] data, int time, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<VideoFrame> frames = [];
        try
        {
            decoder.Decode(H265TestStream.MakePacket(data, time), frames);
            return AllWhole(frames);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return frames.Count == 0;
        }
    }

    /// <summary>Flushes a decoder and checks every frame it holds is whole.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <returns>Whether every frame is whole.</returns>
    private static bool FlushIsWhole(H265Decoder decoder)
    {
        List<VideoFrame> frames = [];
        decoder.Flush(frames);
        return AllWhole(frames);
    }

    /// <summary>Checks that the planes of every frame match its size.</summary>
    /// <param name="frames">The frames.</param>
    /// <returns>Whether every frame is whole.</returns>
    private static bool AllWhole(List<VideoFrame> frames)
    {
        foreach (var frame in frames)
        {
            if (frame.Y.Length < frame.Width * frame.Height || frame.U.Length < frame.ChromaWidth * frame.ChromaHeight)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Truncates data and flips one bit.</summary>
    /// <param name="data">The data.</param>
    /// <param name="mutation">The new length and the bit to flip.</param>
    /// <param name="protectedBytes">The bytes at the start that are left alone.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] data, Mutation mutation, int protectedBytes)
    {
        var copy = data.AsSpan(0, mutation.Length % (data.Length + 1)).ToArray();
        if (copy.Length > protectedBytes)
        {
            var bit = mutation.Bit % ((copy.Length - protectedBytes) * ByteBits);
            copy[protectedBytes + (bit / ByteBits)] ^= (byte)(1 << (bit % ByteBits));
        }

        return copy;
    }

    /// <summary>Which packet to damage, to what length, and which bit to flip.</summary>
    /// <param name="Picture">The packet's index.</param>
    /// <param name="Length">A number that picks the new length.</param>
    /// <param name="Bit">A number that picks the bit to flip.</param>
    private readonly record struct Mutation(int Picture, int Length, int Bit);
}
