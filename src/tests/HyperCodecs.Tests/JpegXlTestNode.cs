// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One node of a Modular prediction tree, in the order the stream lists them.</summary>
/// <param name="Property">The token of the split property (the property number plus one), or zero for a leaf.</param>
/// <param name="Threshold">The packed threshold token of a split, or the packed offset token of a leaf.</param>
/// <param name="Predictor">The predictor token of a leaf.</param>
/// <param name="MultiplierLog">The multiplier exponent token of a leaf.</param>
/// <param name="MultiplierBits">The multiplier bits token of a leaf.</param>
internal readonly record struct JpegXlTestNode(uint Property, uint Threshold, uint Predictor, uint MultiplierLog, uint MultiplierBits)
{
    /// <summary>Creates a leaf with a predictor and no offset or multiplier.</summary>
    /// <param name="predictor">The predictor number.</param>
    /// <returns>The node.</returns>
    internal static JpegXlTestNode Leaf(uint predictor) => new(0, 0, predictor, 0, 0);

    /// <summary>Creates a split on a property.</summary>
    /// <param name="property">The property number.</param>
    /// <param name="threshold">The packed threshold token.</param>
    /// <returns>The node.</returns>
    internal static JpegXlTestNode Split(uint property, uint threshold) => new(property + 1, threshold, 0, 0, 0);
}
