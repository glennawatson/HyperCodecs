// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The part of a segment inside the image, in pixels, before it is snapped to the sub-pixel grid.</summary>
/// <param name="Top">The upper end's row coordinate.</param>
/// <param name="Bottom">The lower end's row coordinate.</param>
/// <param name="TopX">The upper end's column coordinate.</param>
/// <param name="BottomX">The lower end's column coordinate.</param>
/// <param name="Direction">1 when the segment ran downward, -1 when it ran upward.</param>
[DebuggerDisplay("ShapePart Top {Top}, Bottom {Bottom}, TopX {TopX}, BottomX {BottomX}, Direction {Direction}")]
internal readonly record struct ShapePart(double Top, double Bottom, double TopX, double BottomX, int Direction);
