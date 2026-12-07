// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The filled edge count and total geometric length of an outline.</summary>
/// <param name="Count">The filled entries in the edge buffer.</param>
/// <param name="Length">The sum of the edge lengths.</param>
internal readonly record struct SvgDashGeometryMeasuredOutline(int Count, double Length);
