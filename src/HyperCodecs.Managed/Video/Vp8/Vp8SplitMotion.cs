// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Reconstructs the sixteen luma block vectors of SPLITMV macroblocks.</summary>
internal static class Vp8SplitMotion
{
    /// <summary>The edge length of a macroblock in the current grid.</summary>
    private const int Edge = Vp8Modes.BlocksPerEdge;

    /// <summary>The width or height of a half-macroblock group.</summary>
    private const int HalfEdge = Edge >> 1;

    /// <summary>The number of probability values per submode context.</summary>
    private const int SubmodeBranches = 3;

    /// <summary>The split-grouping symbol for four 8×8 groups.</summary>
    private const int FourQuarterBlocks = 2;

    /// <summary>The symbol selecting zero motion without reading a differential.</summary>
    private const int ZeroSubmode = 2;

    /// <summary>The submode context for matching nonzero motion predictors.</summary>
    private const int SameNonzero = 3;

    /// <summary>The submode context for two zero motion predictors.</summary>
    private const int BothZero = 4;

    /// <summary>The submode context for a zero predictor above the group only.</summary>
    private const int AboveZero = 2;

    /// <summary>Gets the tree for selecting a split-motion partition.</summary>
    private static ReadOnlySpan<sbyte> Groupings => [-0x03, 0x02, -0x02, 0x04, 0, -1];

    /// <summary>Gets the fixed probability model for split groupings.</summary>
    private static ReadOnlySpan<byte> GroupingProbabilities => [0x6E, 0x6F, 0x96];

    /// <summary>Gets the tree for selecting each group's vector predictor.</summary>
    private static ReadOnlySpan<sbyte> Submodes => [0, 0x02, -1, 0x04, -0x02, -0x03];

    /// <summary>Gets the probability model by neighboring motion-vector context.</summary>
    private static ReadOnlySpan<byte> SubmodeProbabilities => [0x93, 0x88, 0x12, 0x6A, 0x91, 1, 0xB3, 0x79, 1, 0xDF, 1, 0x22, 0xD0, 1, 1];

    /// <summary>Reads a partition and applies each decoded vector to its entire group.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="probabilities">The active boolean probability table.</param>
    /// <param name="best">The base motion predictor in eighth-sample units.</param>
    /// <param name="edges">The subblock vectors bordering the macroblock.</param>
    /// <param name="vectors">The per-subblock vectors in raster order.</param>
    internal static void Read(
        scoped ref Vp8Boolean bits,
        scoped ReadOnlySpan<byte> probabilities,
        Vp8MotionVector best,
        scoped Vp8MotionEdges edges,
        scoped Span<Vp8MotionVector> vectors)
    {
        var grouping = bits.Symbol(Groupings, GroupingProbabilities, 0);
        var width = grouping switch
        {
            0 => Edge,
            1 or FourQuarterBlocks => HalfEdge,
            _ => 1,
        };
        var height = grouping switch
        {
            1 => Edge,
            0 or FourQuarterBlocks => HalfEdge,
            _ => 1,
        };

        for (var y = 0; y < Edge; y += height)
        {
            for (var x = 0; x < Edge; x += width)
            {
                var index = (y * Edge) + x;
                var left = x == 0 ? edges.Left[y] : vectors[index - 1];
                var above = y == 0 ? edges.Above[x] : vectors[index - Edge];
                var vector = ReadGroup(ref bits, probabilities, best, left, above);
                for (var row = 0; row < height; row++)
                {
                    vectors.Slice(index + (row * Edge), width).Fill(vector);
                }
            }
        }
    }

    /// <summary>Reads one group's motion predictor and optional differential.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="probabilities">The active boolean probability table.</param>
    /// <param name="best">The base motion predictor in eighth-sample units.</param>
    /// <param name="left">The previously decoded values to the left.</param>
    /// <param name="above">The previously decoded values immediately above.</param>
    /// <returns>The decoded vector for the whole subblock group.</returns>
    private static Vp8MotionVector ReadGroup(
        scoped ref Vp8Boolean bits,
        scoped ReadOnlySpan<byte> probabilities,
        Vp8MotionVector best,
        Vp8MotionVector left,
        Vp8MotionVector above)
    {
        var context = Context(left, above);
        var mode = bits.Symbol(Submodes, SubmodeProbabilities.Slice(context * SubmodeBranches, SubmodeBranches), 0);
        return mode switch
        {
            0 => left,
            1 => above,
            ZeroSubmode => default,
            _ => best.Add(Vp8MotionCoding.Read(ref bits, probabilities)),
        };
    }

    /// <summary>Classifies the left and above motion vectors for the submode model.</summary>
    /// <param name="left">The previously decoded values to the left.</param>
    /// <param name="above">The previously decoded values immediately above.</param>
    /// <returns>The index of the relevant subblock probability row.</returns>
    private static int Context(Vp8MotionVector left, Vp8MotionVector above)
    {
        if (left == above)
        {
            return left == default ? BothZero : SameNonzero;
        }

        if (above == default)
        {
            return AboveZero;
        }

        return left == default ? 1 : 0;
    }
}
