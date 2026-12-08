// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Cuts H.263 pictures short, so every reader of the picture hits the end of its data.</summary>
public sealed partial class H263DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed of the truncation test.</summary>
    private const string TruncationSeed = "3mPz9QvR7tYc";

    /// <summary>The number of truncation examples.</summary>
    private const int TruncationCases = 4_000;

    /// <summary>The share of cuts that fall in the header, as one in this many.</summary>
    private const int HeaderCutOneIn = 2;

    /// <summary>Checks that a picture cut short only ever gives whole frames or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedPicture_GivesWholeFramesOrAFormatError()
    {
        var rejected = 0;
        var anyInt = Gen.Int[0, int.MaxValue];
        Gen.Select(anyInt, anyInt, Gen.Int[0, Pictures - 1], static (seed, cut, picture) => new Mutation(seed, picture, cut, 0)).Sample(
            mutation =>
            {
                var clip = Encode(mutation.Seed);
                if (clip is null)
                {
                    return true;
                }

                var packets = clip.Packets.ToList();
                var original = packets[mutation.Picture];
                var random = new SeededRandom(mutation.Length);
                var limit = random.Next(HeaderCutOneIn) == 0 ? Math.Min(HeaderBytes + HeaderBytes, original.Length) : original.Length;
                packets[mutation.Picture] = original[..random.Next(limit)];
                var outcome = DecodeAll(clip, packets);
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: TruncationSeed,
            iter: TruncationCases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }
}
