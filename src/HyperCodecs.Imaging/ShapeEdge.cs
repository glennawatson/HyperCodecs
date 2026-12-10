// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A path segment ready for the rasteriser: ordered top to bottom, with its winding direction kept, and lying within the image's columns.</summary>
/// <param name="Top">The upper end's row coordinate.</param>
/// <param name="Bottom">The lower end's row coordinate.</param>
/// <param name="TopX">The upper end's column coordinate.</param>
/// <param name="Slope">The columns moved per row.</param>
/// <param name="Direction">1 when the segment ran downward, -1 when it ran upward.</param>
[DebuggerDisplay("ShapeEdge Top {Top}, Bottom {Bottom}, TopX {TopX}, Slope {Slope}")]
internal readonly record struct ShapeEdge(float Top, float Bottom, float TopX, float Slope, float Direction);
