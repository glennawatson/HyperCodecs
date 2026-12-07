// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Emf;

/// <summary>The playback settings copied by SaveDC and restored by RestoreDC.</summary>
/// <param name="Map">The world and page mapping.</param>
/// <param name="Pen">The selected pen.</param>
/// <param name="Brush">The selected brush.</param>
/// <param name="Position">The current logical drawing position.</param>
/// <param name="Clip">The active output clipping rectangle, with exclusive right and bottom edges.</param>
/// <param name="Winding">Whether to use the nonzero winding rule instead of alternate filling.</param>
internal readonly record struct EmfDrawingState(
    EmfMapping Map,
    EmfObject Pen,
    EmfObject Brush,
    EmfPoint Position,
    EmfRectangle Clip,
    bool Winding)
{
    /// <summary>Creates a fresh device context with the stock black pen and white brush.</summary>
    /// <param name="size">The output dimensions.</param>
    /// <returns>The default playback settings.</returns>
    internal static EmfDrawingState Create(ImageSize size) =>
        new(EmfMapping.Default, new(EmfObjectKind.Pen, 0, 1), new(EmfObjectKind.Brush, EmfObject.White, 0), default, new(0, 0, size.Width, size.Height), false);
}
