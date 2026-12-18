// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>What part of a source image is drawn, where it lands, and how it is sampled and blended.</summary>
/// <param name="Source">The part of the source image to draw. It must lie inside the source.</param>
/// <param name="Target">Where the source part lands in the destination. It may lie partly or wholly outside the destination.</param>
/// <param name="Sampling">How the source is sampled when the target size differs from the source size.</param>
/// <param name="Blend">How drawn pixels combine with the destination.</param>
[DebuggerDisplay("{Source} to {Target}, {Sampling}, {Blend}, opacity {Opacity}")]
public readonly record struct ImageDrawOptions(ImageRectangle Source, ImageRectangle Target, ImageSampling Sampling, ImageBlendMode Blend)
{
    /// <summary>Gets the part of the destination that may be written, or <see langword="null"/> for the whole destination.</summary>
    public ImageRectangle? Clip { get; init; }

    /// <summary>Gets the opacity applied to every drawn pixel, from 0 (nothing drawn) to 255 (unchanged).</summary>
    public byte Opacity { get; init; } = byte.MaxValue;
}
