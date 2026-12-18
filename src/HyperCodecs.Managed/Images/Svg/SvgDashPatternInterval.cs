// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>A painted interval measured along the path.</summary>
/// <param name="Start">The beginning of the dash.</param>
/// <param name="End">The end of the dash.</param>
internal readonly record struct SvgDashPatternInterval(double Start, double End);
