// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Video.Av1;

namespace HyperCodecs.Tests;

/// <summary>Exercises bounded mutations of AV1 framing and tile syntax.</summary>
public sealed class Av1DecoderFuzzTests
{
    /// <summary>The repeatable CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of packet mutations to sample.</summary>
    private const int Cases = 128;

    /// <summary>Mutates the tile or headers, allowing only documented rejection or a well-sized picture.</summary>
    /// <param name="cancellationToken">Cancels generated test cases.</param>
    /// <returns>The asynchronous sampling operation.</returns>
    [Test]
    public Task Decode_MutatedAv1Packet_IsBounded(CancellationToken cancellationToken)
    {
        var key = Av1DecoderFixtures.Key(show: true, separate: true, cancellationToken);
        var track = Av1DecoderFixtures.Track();
        return Gen.Select(Gen.Int[0, key.Length], Gen.Int[0, key.Length - 1], Gen.Byte, static (length, offset, value) => new Mutation(length, offset, value))
            .SampleAsync(sample => ValidateMutationAsync(track, key, sample, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks decoded dimensions and preserves active bounds after a malformed packet.</summary>
    /// <param name="track">The configured monochrome track.</param>
    /// <param name="key">The unmodified byte sequence.</param>
    /// <param name="sample">The truncation length and changed byte.</param>
    /// <param name="cancellationToken">Cancels packet processing.</param>
    /// <returns>The asynchronous assertions.</returns>
    /// <exception cref="InvalidOperationException">The unmodified fixture configuration is unreadable.</exception>
    private static async Task ValidateMutationAsync(MediaTrack track, byte[] key, Mutation sample, CancellationToken cancellationToken)
    {
        using var decoder = Av1Decoder.Create(track) ?? throw new InvalidOperationException("Cannot open the generated AV1 track.");
        var packet = new MediaPacket();
        List<VideoFrame> frames = [];
        var bytes = key.AsSpan(0, sample.Length).ToArray();
        if (sample.Offset < bytes.Length)
        {
            bytes[sample.Offset] ^= sample.Value;
        }

        Av1DecoderFixtures.Load(packet, bytes, 0, key: true);
        DecodeBounded(decoder, packet, frames, cancellationToken);
        foreach (var frame in frames)
        {
            await Assert.That(frame.Y.Length).IsEqualTo(Av1DecoderFixtures.Area);
            await Assert.That(frame.Width).IsEqualTo(Av1DecoderFixtures.Dimension);
            await Assert.That(frame.Height).IsEqualTo(Av1DecoderFixtures.Dimension);
        }

        decoder.Reset();
        frames.Clear();
        Av1DecoderFixtures.Load(packet, key, 0, key: true);
        decoder.Decode(packet, frames, cancellationToken);
        await Assert.That(frames.Count).IsEqualTo(1);
    }

    /// <summary>Allows damaged or unsupported syntax without hiding unexpected exceptions.</summary>
    /// <param name="decoder">The active decoder.</param>
    /// <param name="packet">The mutated packet.</param>
    /// <param name="frames">Receives any pictures that still decode.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeBounded(Av1Decoder decoder, MediaPacket packet, List<VideoFrame> frames, CancellationToken cancellationToken)
    {
        try
        {
            decoder.Decode(packet, frames, cancellationToken);
        }
        catch (InvalidDataException)
        {
            // Invalid framing or an invalid colour or reference field.
        }
        catch (NotSupportedException)
        {
            // A changed header can enable a mode this decoder does not implement.
        }
    }

    /// <summary>The bounded fields to change in a packet.</summary>
    /// <param name="Length">The prefix length to retain.</param>
    /// <param name="Offset">The position of the XOR mask.</param>
    /// <param name="Value">The bits to flip at the position.</param>
    private readonly record struct Mutation(int Length, int Offset, byte Value);
}
