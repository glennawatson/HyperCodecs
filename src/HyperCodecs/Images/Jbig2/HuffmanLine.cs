// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Describes one canonical prefix and its value or range in an Annex B table.</summary>
/// <param name="PrefixLength">The prefix width, or zero for an unused line.</param>
/// <param name="RangeLength">The number of suffix bits after the prefix.</param>
/// <param name="RangeBase">The value for an all-zero suffix.</param>
/// <param name="Kind">Whether the suffix counts up, counts down, or signals out of band.</param>
internal readonly record struct HuffmanLine(byte PrefixLength, byte RangeLength, long RangeBase, HuffmanLineKind Kind)
{
    /// <summary>Initializes a new instance of the <see cref="HuffmanLine"/> struct with an increasing value range.</summary>
    /// <param name="prefixLength">The prefix width, or zero for an unused line.</param>
    /// <param name="rangeLength">The number of suffix bits.</param>
    /// <param name="rangeBase">The lowest value in the range.</param>
    internal HuffmanLine(byte prefixLength, byte rangeLength, long rangeBase)
        : this(prefixLength, rangeLength, rangeBase, HuffmanLineKind.Increasing)
    {
    }
}
