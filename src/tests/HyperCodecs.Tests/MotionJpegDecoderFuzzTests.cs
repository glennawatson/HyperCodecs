// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Damages Motion JPEG and Motion JPEG 2000 samples and their track descriptions, and checks that decoding gives a frame or a format error.</summary>
public sealed class MotionJpegDecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed of the tests.</summary>
    private const string Seed = "5nQw2LzC8vXe";

    /// <summary>The number of examples.</summary>
    private const int Cases = 3_000;

    /// <summary>The most bytes that are changed.</summary>
    private const int MostChanges = 4;

    /// <summary>The bytes at the start of a sample that hold its headers.</summary>
    private const int HeaderBytes = 96;

    /// <summary>The kinds of damage.</summary>
    private const int Kinds = 6;

    /// <summary>The kind of damage that cuts the sample short.</summary>
    private const int KindTruncate = 2;

    /// <summary>The kind of damage that changes the track configuration.</summary>
    private const int KindConfiguration = 3;

    /// <summary>The kind of damage that changes the declared size.</summary>
    private const int KindSize = 4;

    /// <summary>The ways a picture size is wrong.</summary>
    private const int SizeChange = 5;

    /// <summary>The valid samples.</summary>
    private static readonly MotionJpegSample[] Samples = MotionJpegSamples.Build();

    /// <summary>The ways that decoding can end.</summary>
    private enum Outcome
    {
        /// <summary>A frame was made.</summary>
        Decoded = 0,

        /// <summary>The input was refused with a format error.</summary>
        Rejected = 1,

        /// <summary>Something else happened.</summary>
        Broken = 2,
    }

    /// <summary>Checks that every valid sample decodes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ValidSamples_GiveAFrame()
    {
        foreach (var sample in Samples)
        {
            await Assert.That(Decode(sample, sample.Data, sample.Configuration, sample.Width, sample.Height)).IsEqualTo(Outcome.Decoded);
        }
    }

    /// <summary>Checks that damaged samples only ever give a frame or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedSample_GivesAFrameOrAFormatError()
    {
        var rejected = 0;
        Gen.Select(Gen.Int[0, Samples.Length - 1], Gen.Int[0, int.MaxValue], static (sample, seed) => new Damage(sample, seed)).Sample(
            damage =>
            {
                var outcome = Damaged(damage);
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Decodes a damaged copy of a sample.</summary>
    /// <param name="damage">The sample and the seed of the damage.</param>
    /// <returns>The outcome.</returns>
    private static Outcome Damaged(Damage damage)
    {
        var sample = Samples[damage.Sample];
        var random = new SeededRandom(damage.Seed);
        var data = sample.Data;
        var configuration = sample.Configuration;
        var width = sample.Width;
        var height = sample.Height;
        var kind = random.Next(Kinds);
        if (kind == 0)
        {
            data = Change(data, random, data.Length);
        }
        else if (kind == 1)
        {
            data = Change(data, random, Math.Min(HeaderBytes, data.Length));
        }
        else if (kind == KindTruncate)
        {
            data = data[..random.Next(data.Length)];
        }
        else if (kind == KindConfiguration)
        {
            configuration = Change(configuration, random, configuration.Length);
        }
        else if (kind == KindSize)
        {
            width += random.Next(SizeChange) - 1;
            height += random.Next(SizeChange) - 1;
        }
        else
        {
            data = data[..random.Next(Math.Min(HeaderBytes, data.Length))];
        }

        return Decode(sample, data, configuration, width, height);
    }

    /// <summary>Changes a few bytes.</summary>
    /// <param name="source">The bytes.</param>
    /// <param name="random">The source of the changes.</param>
    /// <param name="limit">The number of bytes at the start that may change.</param>
    /// <returns>The changed copy.</returns>
    private static byte[] Change(byte[] source, SeededRandom random, int limit)
    {
        var copy = source.ToArray();
        if (limit == 0)
        {
            return copy;
        }

        var count = 1 + random.Next(MostChanges);
        for (var change = 0; change < count; change++)
        {
            copy[random.Next(limit)] = (byte)random.Next(byte.MaxValue + 1);
        }

        return copy;
    }

    /// <summary>Decodes a sample.</summary>
    /// <param name="sample">The sample the codec comes from.</param>
    /// <param name="data">The bytes to decode.</param>
    /// <param name="configuration">The track configuration.</param>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <returns>The outcome.</returns>
    private static Outcome Decode(MotionJpegSample sample, byte[] data, byte[] configuration, int width, int height)
    {
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, sample.Codec, 0, 0, 0, width, height, configuration));
        if (decoder is null)
        {
            return Outcome.Rejected;
        }

        try
        {
            var packet = new MediaPacket();
            data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
            List<VideoFrame> output = [];
            decoder.Decode(packet, output);
            return output.Count == 1 && output[0].Width == width && output[0].Height == height ? Outcome.Decoded : Outcome.Broken;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return Outcome.Rejected;
        }
    }

    /// <summary>One piece of damage.</summary>
    /// <param name="Sample">The index of the sample.</param>
    /// <param name="Seed">The seed that chooses the damage.</param>
    private readonly record struct Damage(int Sample, int Seed);
}
