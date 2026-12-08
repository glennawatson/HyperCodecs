// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>The coded palette layout and the caller's visible output tile.</summary>
/// <param name="Padded">The coded dimensions rounded to the AV1 mode grid.</param>
/// <param name="Target">The visible output and its canvas stride.</param>
/// <param name="Frame">The frame's coding flags.</param>
/// <param name="FullRange">Whether the luma samples are already full range.</param>
internal readonly record struct Av1TileDecode(ImageSize Padded, Av1RasterTarget Target, Av1StillFrame Frame, bool FullRange)
{
    /// <summary>Gets a value indicating whether output preserves coded luma instead of converting to RGBA.</summary>
    internal bool NativeLuma { get; init; }

    /// <summary>Gets a value indicating whether average blocks may signal a recursive intra filter.</summary>
    internal bool FilterIntra { get; init; }
}
