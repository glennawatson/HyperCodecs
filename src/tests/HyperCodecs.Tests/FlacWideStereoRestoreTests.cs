// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Flac;

namespace HyperCodecs.Tests;

/// <summary>Checks that 33-bit stereo is restored the same way for every block length, whether the vector or the one-by-one path handles the samples.</summary>
public sealed class FlacWideStereoRestoreTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O3";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 400;

    /// <summary>The most samples of a block: more than the widest vector holds twice over.</summary>
    private const int MostSamples = 70;

    /// <summary>The largest size of a 33-bit difference.</summary>
    private const long Limit = 1L << 32;

    /// <summary>Checks the restored channels against the definition in RFC 9639.</summary>
    /// <param name="assignment">The stereo assignment.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FlacWideStereo.LeftSide)]
    [Arguments(FlacWideStereo.SideRight)]
    [Arguments(FlacWideStereo.MidSide)]
    public async Task Restore_AnyLength_MatchesTheDefinition(int assignment)
    {
        var blocks = Gen.Int[0, MostSamples].SelectMany(static count => Gen.Select(Gen.Long[-Limit, Limit].Array[count], Gen.Int.Array[count]));
        blocks.Sample(block => Matches(assignment, block.Item1, block.Item2), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(assignment).IsGreaterThanOrEqualTo(FlacWideStereo.LeftSide);
    }

    /// <summary>Restores a block and compares it with the definition.</summary>
    /// <param name="assignment">The stereo assignment.</param>
    /// <param name="side">The 33-bit differences.</param>
    /// <param name="other">The narrow channel.</param>
    /// <returns>Whether every sample matches.</returns>
    private static bool Matches(int assignment, long[] side, int[] other)
    {
        var left = new int[side.Length];
        var right = new int[side.Length];
        other.CopyTo(assignment == FlacWideStereo.SideRight ? right : left, 0);
        FlacWideStereo.Restore(side, left, right, assignment);
        for (var index = 0; index < side.Length; index++)
        {
            var expectedRight = assignment switch
            {
                FlacWideStereo.LeftSide => other[index] - side[index],
                FlacWideStereo.MidSide => other[index] - (side[index] >> 1),
                _ => other[index],
            };
            if (right[index] != (int)expectedRight || left[index] != (int)(expectedRight + side[index]))
            {
                return false;
            }
        }

        return true;
    }
}
