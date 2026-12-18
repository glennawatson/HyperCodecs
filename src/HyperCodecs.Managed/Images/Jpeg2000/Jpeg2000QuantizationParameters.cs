// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The resolved coding depth and reconstruction step for one subband.</summary>
/// <param name="BitPlanes">The number of available magnitude bits, including leading zero planes.</param>
/// <param name="Scale">The irreversible step size, or zero for the reversible transform.</param>
internal readonly record struct Jpeg2000QuantizationParameters(int BitPlanes, float Scale)
{
    /// <summary>Gets or initializes the component's Maxshift value (T.800 H-3).</summary>
    internal int RegionShift { get; init; }

    /// <summary>Gets the nominal number of coded magnitude planes, including the ROI extension.</summary>
    internal int CodedBitPlanes => BitPlanes + RegionShift;
}
