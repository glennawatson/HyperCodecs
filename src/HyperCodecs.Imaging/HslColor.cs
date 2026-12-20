// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A colour as hue, saturation and lightness, the way a colour chooser that mixes with white and black shows it.</summary>
/// <param name="Hue">The hue in degrees, from 0 to 360; 0 and 360 are both red.</param>
/// <param name="Saturation">How far the colour is from grey, from 0 to 1.</param>
/// <param name="Lightness">How light the colour is, from 0 for black through 0.5 for the pure hue to 1 for white.</param>
[DebuggerDisplay("HslColor: {Hue} deg, {Saturation}, {Lightness}")]
public readonly record struct HslColor(float Hue, float Saturation, float Lightness);
