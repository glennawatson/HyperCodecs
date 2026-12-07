// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The properties available at a Modular sample.</summary>
/// <param name="Size">The channel dimensions.</param>
/// <param name="Channel">The channel index.</param>
/// <param name="X">The sample column.</param>
/// <param name="Y">The sample row.</param>
/// <param name="Neighbours">The available nearby reconstructed samples.</param>
/// <param name="PreviousGradient">The left sample's gradient, or zero at the start of a row.</param>
/// <param name="WeightedError">The signed worst neighbouring weighted predictor error.</param>
/// <param name="Meta">Whether the sample belongs to a palette table.</param>
internal readonly record struct JpegXlSample(
    ImageSize Size,
    int Channel,
    int X,
    int Y,
    JpegXlNeighbours Neighbours,
    int PreviousGradient,
    int WeightedError,
    bool Meta);
