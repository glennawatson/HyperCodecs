// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>A viewport or local clip path, intersected with its enclosing clip.</summary>
/// <param name="Box">The clip rectangle in user coordinates.</param>
/// <param name="Inverse">The map from device into clip user coordinates.</param>
/// <param name="Path">The resolved clip path, or null for a rectangular viewport clip.</param>
/// <param name="Parent">The outer clip, if present.</param>
internal sealed record SvgClip(SvgViewBox Box, Matrix3x2 Inverse, SvgClipPath? Path, SvgClip? Parent);
