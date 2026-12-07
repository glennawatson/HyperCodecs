// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The compact chroma samples and vertical interpolation weight for one output row.</summary>
/// <param name="topBlue">The earlier blue chroma samples.</param>
/// <param name="bottomBlue">The later blue chroma samples.</param>
/// <param name="topRed">The earlier red chroma samples.</param>
/// <param name="bottomRed">The later red chroma samples.</param>
/// <param name="weight">The fraction of the later row.</param>
internal readonly ref struct TiffYCbCrChromaRows(
    ReadOnlySpan<byte> topBlue,
    ReadOnlySpan<byte> bottomBlue,
    ReadOnlySpan<byte> topRed,
    ReadOnlySpan<byte> bottomRed,
    float weight)
{
    /// <summary>Gets the earlier blue chroma samples.</summary>
    internal ReadOnlySpan<byte> TopBlue { get; } = topBlue;

    /// <summary>Gets the later blue chroma samples.</summary>
    internal ReadOnlySpan<byte> BottomBlue { get; } = bottomBlue;

    /// <summary>Gets the earlier red chroma samples.</summary>
    internal ReadOnlySpan<byte> TopRed { get; } = topRed;

    /// <summary>Gets the later red chroma samples.</summary>
    internal ReadOnlySpan<byte> BottomRed { get; } = bottomRed;

    /// <summary>Gets the fraction of the second chroma row.</summary>
    internal float Weight { get; } = weight;
}
