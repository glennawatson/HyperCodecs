// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks VP8 display and error handling after changing and truncating a keyframe.</summary>
public sealed class Vp8DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 256;

    /// <summary>The width of the keyframe.</summary>
    private const int Width = 33;

    /// <summary>The height of the keyframe.</summary>
    private const int Height = 19;

    /// <summary>Checks that decoded frames honour the display flag and format errors produce no output.</summary>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    public void Decode_MutatedKeyframe_HonoursShowFrameOrThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Vp8DecoderFixtures.Key(Width, Height, cancellationToken).Data.ToArray();
        Gen.Select(Gen.Int[0, source.Length - 1], Gen.Byte, Gen.Int[1, source.Length], static (position, value, length) => new Mutation(position, value, length))
            .Sample(mutation => CheckMutation(source, mutation, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Applies one mutation and decodes the result.</summary>
    /// <param name="source">The original packet bytes.</param>
    /// <param name="mutation">The byte to change and the length to keep.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the output matches the frame tag or a format error left the output empty.</returns>
    private static bool CheckMutation(byte[] source, Mutation mutation, CancellationToken cancellationToken)
    {
        const byte ShowFrame = 0x10;
        var bytes = source.AsSpan(0, mutation.Length).ToArray();
        if (mutation.Position < bytes.Length)
        {
            bytes[mutation.Position] = mutation.Value;
        }

        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 0, true));
        using var decoder = Vp8Decoder.Create(Vp8DecoderFixtures.Track(Width, Height));
        List<VideoFrame> frames = [];
        try
        {
            Required.Value(decoder).Decode(packet, frames, cancellationToken);
            return (bytes[0] & ShowFrame) == 0
                ? frames.Count == 0
                : frames.Count == 1 && frames[0].Width == Width && frames[0].Height == Height;
        }
        catch (InvalidDataException)
        {
            return frames.Count == 0;
        }
    }

    /// <summary>One mutation of the keyframe.</summary>
    /// <param name="Position">The byte to replace.</param>
    /// <param name="Value">The new value.</param>
    /// <param name="Length">The number of bytes kept.</param>
    private readonly record struct Mutation(int Position, byte Value, int Length);
}
