// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A colour as hue, saturation and value, which is how a colour chooser lets people move through colours.</summary>
/// <param name="Hue">The hue in degrees, from 0 to 360; 0 and 360 are both red.</param>
/// <param name="Saturation">How far the colour is from grey, from 0 to 1.</param>
/// <param name="Value">How bright the colour is, from 0 for black to 1.</param>
[DebuggerDisplay("HsvColor: {Hue} deg, {Saturation}, {Value}")]
public readonly record struct HsvColor(float Hue, float Saturation, float Value);
