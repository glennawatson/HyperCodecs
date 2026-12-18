// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The symbol positioning, composition and refinement settings of a text region.</summary>
/// <param name="Size">The dimensions of the destination bitmap.</param>
/// <param name="Instances">The total number of symbol instances.</param>
/// <param name="StripSize">The number of pixels in the secondary direction of a strip.</param>
/// <param name="Right">Whether the reference corner is on the right.</param>
/// <param name="Bottom">Whether the reference corner is on the bottom.</param>
/// <param name="Transposed">Whether the primary reading direction is vertical.</param>
/// <param name="Operation">The symbol composition operator.</param>
/// <param name="Black">Whether the text region starts black.</param>
/// <param name="DeltaAlong">The signed offset added to each primary coordinate delta within a strip.</param>
/// <param name="Refinement">The refinement settings when symbol instances may be refined.</param>
internal readonly record struct TextSettings(
    ImageSize Size,
    int Instances,
    int StripSize,
    bool Right,
    bool Bottom,
    bool Transposed,
    byte Operation,
    bool Black,
    int DeltaAlong,
    RefinementSettings? Refinement)
{
    /// <summary>Sets the text layout for a composed dictionary symbol as specified in T.88 Table 17.</summary>
    /// <param name="size">The dictionary symbol dimensions.</param>
    /// <param name="instances">The number of components in the symbol.</param>
    /// <param name="refinement">The dictionary's refinement template.</param>
    /// <returns>The aggregate text layout.</returns>
    internal static TextSettings ForAggregate(ImageSize size, int instances, RefinementSettings refinement) =>
        new(size, instances, 1, Right: false, Bottom: false, Transposed: false, Operation: 0, Black: false, DeltaAlong: 0, refinement);
}
