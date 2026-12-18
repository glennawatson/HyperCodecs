// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The inputs that determine the tile's coefficient layout and reconstruction.</summary>
/// <param name="Bounds">The tile's absolute reference-grid bounds.</param>
/// <param name="Coding">The coding parameters for the tile.</param>
/// <param name="Channels">The packed output channel mapping, when used.</param>
/// <param name="Components">The number of full-resolution component planes.</param>
/// <param name="DecodedBounds">The tile bounds at the output resolution.</param>
/// <param name="Reduction">The finest wavelet resolutions omitted from reconstruction.</param>
internal readonly record struct Jpeg2000TilePlan(Jpeg2000Bounds Bounds, Jpeg2000HeaderCoding Coding, Jp2Channels Channels, int Components, Jpeg2000Bounds DecodedBounds, int Reduction)
{
    /// <summary>Gets the finest resolution included in synthesis.</summary>
    internal int MaximumResolution => Coding.Levels - Reduction;
}
