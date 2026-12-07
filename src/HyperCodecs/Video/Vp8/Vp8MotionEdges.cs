// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>The retained motion vectors along the above and left edges of a macroblock.</summary>
/// <param name="above">The previously decoded values immediately above.</param>
/// <param name="left">The previously decoded values to the left.</param>
internal readonly ref struct Vp8MotionEdges(Span<Vp8MotionVector> above, Span<Vp8MotionVector> left)
{
    /// <summary>Gets the four vectors bordering the top.</summary>
    internal Span<Vp8MotionVector> Above { get; } = above;

    /// <summary>Gets the four vectors bordering the left.</summary>
    internal Span<Vp8MotionVector> Left { get; } = left;

    /// <summary>Retains a uniform vector for both neighbors of the next macroblock.</summary>
    /// <param name="vector">The motion vector in eighth-sample units.</param>
    internal void Set(Vp8MotionVector vector)
    {
        Above.Fill(vector);
        Left.Fill(vector);
    }

    /// <summary>Retains the bottom and right edges of an independently partitioned macroblock.</summary>
    /// <param name="vectors">The per-subblock vectors in raster order.</param>
    internal void SetSplit(ReadOnlySpan<Vp8MotionVector> vectors)
    {
        const int edge = Vp8Modes.BlocksPerEdge;
        vectors[(edge * (edge - 1))..].CopyTo(Above);
        for (var row = 0; row < edge; row++)
        {
            Left[row] = vectors[((row + 1) * edge) - 1];
        }
    }
}
