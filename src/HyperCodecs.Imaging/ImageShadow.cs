// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A blurred, tinted copy of a layer's outline, drawn beneath it. With no offset it is a glow.</summary>
/// <param name="OffsetX">How far right of the layer the shadow falls.</param>
/// <param name="OffsetY">How far below the layer the shadow falls.</param>
/// <param name="Deviation">The blur's standard deviation in pixels, from 0 to <see cref="ImageBlur.MaximumDeviation"/>.</param>
/// <param name="Color">The straight colour; its alpha sets the shadow's strength.</param>
[DebuggerDisplay("ImageShadow {OffsetX},{OffsetY} blur {Deviation} {Color}")]
public readonly record struct ImageShadow(int OffsetX, int OffsetY, float Deviation, ImageColor Color);
