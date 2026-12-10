// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Svg;

/// <summary>A parsed SVG length whose percentage reference is not known yet.</summary>
/// <param name="Number">The number, or NaN when the text was not a number.</param>
/// <param name="Scale">The user units per unit, or NaN for an unknown unit; unused for a percentage.</param>
/// <param name="Percent">Whether the length is a percentage.</param>
[DebuggerDisplay("SvgPendingLength {Number} x {Scale}, percent {Percent}")]
internal readonly record struct SvgPendingLength(float Number, float Scale, bool Percent);
