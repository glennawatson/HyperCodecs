// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>A paint sample at a normalized gradient position.</summary>
/// <param name="Offset">The position along the gradient, between zero and one.</param>
/// <param name="Color">The colour and alpha at this position.</param>
internal readonly record struct SvgGradientStop(float Offset, SvgColor Color);
