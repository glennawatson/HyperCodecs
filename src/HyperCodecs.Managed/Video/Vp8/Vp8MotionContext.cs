// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Derives the RFC 6386 §16.3 mode probabilities and vector predictors.</summary>
internal static class Vp8MotionContext
{
    /// <summary>The number of branches in the whole-block motion-mode tree.</summary>
    private const int ModeBranches = 4;

    /// <summary>The score and probability column for the near vector.</summary>
    private const int NearIndex = 2;

    /// <summary>The probability column for split prediction.</summary>
    private const int SplitIndex = 3;

    /// <summary>The weight of a neighboring macroblock sharing a full edge.</summary>
    private const int FullWeight = 2;

    /// <summary>The prediction margin outside the frame in subpixel units.</summary>
    private const int Margin = Vp8Decode.MacroblockEdge * Vp8MotionVector.FractionScale;

    /// <summary>Gets the tree for selecting a whole-block motion mode.</summary>
    private static ReadOnlySpan<sbyte> Modes => [0, 0x02, -1, 0x04, -0x02, 0x06, -0x03, -0x04];

    /// <summary>Gets the fixed probabilities by predictor score.</summary>
    private static ReadOnlySpan<byte> Probabilities =>
    [
        0x07, 0x01, 0x01, 0x8F,
        0x0E, 0x12, 0x0E, 0x6B,
        0x87, 0x40, 0x39, 0x44,
        0x3C, 0x38, 0x80, 0x41,
        0x9F, 0x86, 0x80, 0x22,
        0xEA, 0xBC, 0x80, 0x1C,
    ];

    /// <summary>Reads the inter mode from neighboring vectors weighted by edge adjacency.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="neighbors">The previously decoded contexts beside the current block.</param>
    /// <param name="reference">The reference frame selector.</param>
    /// <param name="update">The reference assignments and sign conventions for the current frame.</param>
    /// <returns>The decoded values for the current frame or prediction unit.</returns>
    internal static Vp8MotionChoice Read(scoped ref Vp8Boolean bits, scoped in Vp8MotionNeighbors neighbors, Vp8Reference reference, in Vp8ReferenceUpdate update)
    {
        Span<Vp8VectorScore> scores = stackalloc Vp8VectorScore[ModeBranches];
        scores.Clear();
        var used = 1;
        var bias = update.Bias(reference);
        var split = Observe(neighbors.Above, FullWeight, bias, update, scores, ref used)
            + Observe(neighbors.Left, FullWeight, bias, update, scores, ref used)
            + Observe(neighbors.Diagonal, 1, bias, update, scores, ref used);
        if (scores[NearIndex].Weight > scores[1].Weight)
        {
            var first = scores[1];
            scores[1] = scores[NearIndex];
            scores[NearIndex] = first;
        }

        Span<byte> probabilities =
        [
            Probabilities[scores[0].Weight * ModeBranches],
            Probabilities[(scores[1].Weight * ModeBranches) + 1],
            Probabilities[(scores[NearIndex].Weight * ModeBranches) + NearIndex],
            Probabilities[(split * ModeBranches) + SplitIndex],
        ];
        var mode = (Vp8InterMode)bits.Symbol(Modes, probabilities, 0);
        var best = scores[1].Weight >= scores[0].Weight ? scores[1].Vector : default;
        return new(mode, scores[1].Vector, scores[NearIndex].Vector, best);
    }

    /// <summary>Clamps a predicted vector to the macroblock's extended frame borders.</summary>
    /// <param name="vector">The motion vector in eighth-sample units.</param>
    /// <param name="block">The current reconstruction rectangle and plane stride.</param>
    /// <param name="rows">The number of rows in the padded reconstruction plane.</param>
    /// <returns>The value limited to the legal prediction range.</returns>
    internal static Vp8MotionVector Clamp(Vp8MotionVector vector, Vp8Block block, int rows)
    {
        const int Scale = Vp8MotionVector.FractionScale;
        return new(
            Math.Clamp(vector.X, (-block.X * Scale) - Margin, ((block.Stride - block.X - block.Edge) * Scale) + Margin),
            Math.Clamp(vector.Y, (-block.Y * Scale) - Margin, ((rows - block.Y - block.Edge) * Scale) + Margin));
    }

    /// <summary>Applies the neighbor's reference sign and accumulates its vector score.</summary>
    /// <param name="neighbor">The previously reconstructed neighboring macroblock.</param>
    /// <param name="weight">The score contributed by this neighboring macroblock.</param>
    /// <param name="bias">Whether the current reference reverses the motion direction.</param>
    /// <param name="update">The reference assignments and sign conventions for the current frame.</param>
    /// <param name="scores">The accumulated scores by distinct candidate vector.</param>
    /// <param name="used">The number of occupied candidate scores.</param>
    /// <returns>The split-mode weight contribution.</returns>
    private static int Observe(
        Vp8MotionBlock neighbor,
        int weight,
        bool bias,
        in Vp8ReferenceUpdate update,
        scoped Span<Vp8VectorScore> scores,
        ref int used)
    {
        if (neighbor.Reference == Vp8Reference.Intra)
        {
            return 0;
        }

        var vector = bias == update.Bias(neighbor.Reference) ? neighbor.Vector : neighbor.Vector.Negate();
        var index = 0;
        while (index < used && scores[index].Vector != vector)
        {
            index++;
        }

        if (index == used)
        {
            used++;
        }

        scores[index] = new(vector, scores[index].Weight + weight);
        return neighbor.Mode == Vp8InterMode.Split ? weight : 0;
    }

    /// <summary>One motion-vector candidate and its accumulated neighbor weight.</summary>
    /// <param name="Vector">The motion vector in eighth-sample units.</param>
    /// <param name="Weight">The score contributed by this neighboring macroblock.</param>
    private readonly record struct Vp8VectorScore(Vp8MotionVector Vector, int Weight);
}
