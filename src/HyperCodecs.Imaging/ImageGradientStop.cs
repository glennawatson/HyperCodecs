// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A colour at a point along a gradient.</summary>
/// <param name="Offset">Where along the gradient, from 0 at its start to 1 at its end.</param>
/// <param name="Color">The straight colour.</param>
[DebuggerDisplay("ImageGradientStop {Offset} {Color}")]
public readonly record struct ImageGradientStop(float Offset, ImageColor Color);
