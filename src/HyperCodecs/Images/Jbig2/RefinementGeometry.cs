// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Maps a refined bitmap onto the reference bitmap.</summary>
/// <param name="Size">The dimensions of the refined bitmap.</param>
/// <param name="ReferenceSize">The dimensions of the reference bitmap.</param>
/// <param name="OffsetX">The reference bitmap origin relative to the refined bitmap in columns.</param>
/// <param name="OffsetY">The reference bitmap origin relative to the refined bitmap in rows.</param>
internal readonly record struct RefinementGeometry(ImageSize Size, ImageSize ReferenceSize, int OffsetX, int OffsetY)
{
    /// <summary>Resolves a text instance's refinement geometry as specified by T.88 Table 12.</summary>
    /// <param name="reference">The original symbol dimensions.</param>
    /// <param name="width">The signed change in width.</param>
    /// <param name="height">The signed change in height.</param>
    /// <param name="x">The coded horizontal reference delta.</param>
    /// <param name="y">The coded vertical reference delta.</param>
    /// <returns>The refined dimensions and reference origin.</returns>
    internal static RefinementGeometry FromDeltas(ImageSize reference, int width, int height, int x, int y) => new(
        new(TextArithmetic.ValidateCoordinate((long)reference.Width + width), TextArithmetic.ValidateCoordinate((long)reference.Height + height)),
        reference,
        TextArithmetic.ValidateCoordinate((long)(width >> 1) + x),
        TextArithmetic.ValidateCoordinate((long)(height >> 1) + y));
}
