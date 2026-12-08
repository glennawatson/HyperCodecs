// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>The test raster, pattern dictionary and halftone encoding parameters.</summary>
/// <param name="Canvas">The image dimensions.</param>
/// <param name="Pattern">The tile dimensions of one pattern.</param>
/// <param name="Grid">The number and placement of pattern cells.</param>
/// <param name="Count">The number of dictionary patterns.</param>
/// <param name="Operation">The halftone combination operator.</param>
/// <param name="Arithmetic">Whether to use arithmetic coding instead of doubly modified read.</param>
/// <param name="Template">The arithmetic template to signal.</param>
/// <param name="Skip">Whether to omit wholly clipped gray values.</param>
/// <param name="Black">Whether to start the region black.</param>
/// <param name="Globals">Whether to put the pattern dictionary in a separate global stream.</param>
internal readonly record struct Jbig2HalftoneInputOptions(
    ImageSize Canvas,
    ImageSize Pattern,
    Jbig2HalftoneInputGrid Grid,
    int Count,
    byte Operation,
    bool Arithmetic,
    int Template,
    bool Skip,
    bool Black,
    bool Globals)
{
    /// <summary>Gets a value indicating whether to encode an out-of-range dictionary index.</summary>
    internal bool InvalidValue { get; init; }

    /// <summary>Gets the emitted halftone region segment type.</summary>
    internal byte RegionType { get; init; } = SegmentPayloads.LosslessHalftone;
}
