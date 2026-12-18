// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>A union of child silhouettes and an optional clip on their enclosing definition.</summary>
/// <param name="Shapes">The geometry whose silhouettes are combined.</param>
/// <param name="Intersection">The clip applied to the combined silhouette, if present.</param>
internal sealed record SvgClipPath(List<SvgClipShape> Shapes, SvgClipPath? Intersection);
