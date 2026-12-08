// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Damages the configuration and the slices of FFV1 clips and seals their checksums again, so the damage reaches the decoder.</summary>
public sealed partial class Ffv1DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed of the sealed damage tests.</summary>
    private const string SealedSeed = "1rQ0aZtIvGm8";

    /// <summary>The number of sealed examples.</summary>
    private const int SealedCases = 2_000;

    /// <summary>Checks that a packet with changed slices and good checksums gives a whole frame or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SealedDamagedPacket_GivesAWholeFrameOrAFormatError()
    {
        var rejected = 0;
        var anyInt = Gen.Int[0, int.MaxValue];
        Gen.Select(anyInt, anyInt, static (seed, damage) => new Mutation(seed, damage, 0)).Sample(
            pair =>
            {
                var clip = Encode(pair.Seed);
                using var decoder = Required.Value(VideoDecoders.Create(clip.Track));
                var outcome = DecodePacket(decoder, Ffv1TestSeal.DamagePacket(clip.Packet.Data.ToArray(), new(pair.Length)));
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: SealedSeed,
            iter: SealedCases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Checks that a configuration with changed bytes and a good checksum gives no decoder or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_SealedDamagedConfiguration_GivesNoDecoderOrAFormatError()
    {
        var rejected = 0;
        var anyInt = Gen.Int[0, int.MaxValue];
        Gen.Select(anyInt, anyInt, static (seed, damage) => new Mutation(seed, damage, 0)).Sample(
            pair =>
            {
                var clip = Encode(pair.Seed);
                var track = clip.Track with { Configuration = Ffv1TestSeal.DamageConfiguration(clip.Track.Configuration.ToArray(), new(pair.Length)) };
                var outcome = DecodeWith(track, clip.Packet.Data.ToArray());
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: SealedSeed,
            iter: SealedCases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }
}
