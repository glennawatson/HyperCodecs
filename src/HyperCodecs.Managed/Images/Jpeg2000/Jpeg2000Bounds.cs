// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A half-open rectangle in the JPEG 2000 reference grid or a reduced grid.</summary>
/// <param name="Left">The first horizontal sample coordinate.</param>
/// <param name="Top">The first vertical sample coordinate.</param>
/// <param name="Right">The exclusive horizontal end.</param>
/// <param name="Bottom">The exclusive vertical end.</param>
internal readonly record struct Jpeg2000Bounds(uint Left, uint Top, uint Right, uint Bottom)
{
    /// <summary>Gets the number of columns and rows.</summary>
    internal ImageSize Size => new((int)(Right - Left), (int)(Bottom - Top));

    /// <summary>Gets whether the rectangle has at least one sample on both axes.</summary>
    internal bool HasSamples => Right != Left && Bottom != Top;

    /// <summary>Divides a reference-grid coordinate by the sample spacing, rounding up.</summary>
    /// <param name="coordinate">The reference-grid coordinate or extent.</param>
    /// <param name="spacing">The positive sample spacing.</param>
    /// <returns>The rounded component coordinate or extent.</returns>
    internal static uint DivideUp(uint coordinate, ulong spacing) => (uint)((coordinate + spacing - 1) / spacing);

    /// <summary>Maps both edges to the reduced grid (T.800 B-14).</summary>
    /// <param name="levels">The number of dyadic reductions.</param>
    /// <returns>The reduced bounds, which may contain no samples.</returns>
    internal Jpeg2000Bounds Reduce(int levels)
    {
        var round = (1UL << levels) - 1;
        return new(RoundDown(Left, round, levels), RoundDown(Top, round, levels), RoundDown(Right, round, levels), RoundDown(Bottom, round, levels));
    }

    /// <summary>Maps reference-grid edges to a component lattice (T.800 B-1 and B-5).</summary>
    /// <param name="horizontal">The horizontal sample spacing.</param>
    /// <param name="vertical">The vertical sample spacing.</param>
    /// <returns>The component bounds.</returns>
    internal Jpeg2000Bounds Sample(int horizontal, int vertical) =>
        new(DivideUp(Left, (uint)horizontal), DivideUp(Top, (uint)vertical), DivideUp(Right, (uint)horizontal), DivideUp(Bottom, (uint)vertical));

    /// <summary>Divides an unsigned grid coordinate with rounding up without overflowing SIZ fields.</summary>
    /// <param name="coordinate">The coordinate to reduce.</param>
    /// <param name="round">The rounding bias.</param>
    /// <param name="levels">The reduction exponent.</param>
    /// <returns>The reduced coordinate.</returns>
    private static uint RoundDown(uint coordinate, ulong round, int levels) => (uint)((coordinate + round) >> levels);
}
