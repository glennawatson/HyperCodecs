// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Video.Vp9;

namespace HyperCodecs.Tests;

/// <summary>Exercises malformed lengths and near-valid VP9 probability streams.</summary>
public sealed class Vp9DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per mutation property.</summary>
    private const int Cases = 256;

    /// <summary>The side of the keyframe used as the mutation seed.</summary>
    private const int Side = Vp9DecoderFixtures.RedSide;

    /// <summary>The first byte of the compressed header in the mutation seed.</summary>
    private const int HeaderBytes = 18;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Checks that truncations and mutations cannot leak partial output or cause indexing failures.</summary>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    public void Decode_MutatedEntropy_ProducesBoundedOutput(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(Vp9DecoderFixtures.Red);
        Gen.Select(Gen.Int[HeaderBytes, source.Length], Gen.Int[0, ((source.Length - HeaderBytes) * ByteBits) - 1], static (length, bit) => new Mutation(length, bit))
            .Sample(mutation => CheckMutation(source, mutation, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks the result of flipping an entropy bit and optionally truncating the packet.</summary>
    /// <param name="source">The original packet bytes.</param>
    /// <param name="mutation">The new length and mutation bit.</param>
    /// <param name="cancellationToken">Cancels packet decoding.</param>
    /// <returns>Whether decoding only produced a full picture or a format error.</returns>
    private static bool CheckMutation(ReadOnlySpan<byte> source, Mutation mutation, CancellationToken cancellationToken)
    {
        var (length, bit) = mutation;
        var packet = new MediaPacket();
        var coded = packet.Begin(0, source.Length, 0, 0, true);
        source.CopyTo(coded);
        coded[HeaderBytes + (bit / ByteBits)] ^= (byte)(1 << (bit % ByteBits));
        _ = packet.Begin(0, length, 0, 0, true);
        using var decoder = Vp9Decoder.Create(new(0, MediaTrackKind.Video, MediaCodec.Vp9, 0, 0, 0, Side, Side, default));
        List<VideoFrame> frames = [];
        try
        {
            Required.Value(decoder).Decode(packet, frames, cancellationToken);
            return frames.Count == 1 && frames[0].Width == Side && frames[0].Height == Side && frames[0].Y.Length == Side * Side;
        }
        catch (InvalidDataException)
        {
            return frames.Count == 0;
        }
    }

    /// <summary>One mutation of the independent fixture.</summary>
    /// <param name="Length">The number of bytes passed to the decoder.</param>
    /// <param name="Bit">The entropy bit to flip.</param>
    private readonly record struct Mutation(int Length, int Bit);
}
