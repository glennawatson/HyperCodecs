// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Controls reference picture resampling for an H.263+ predicted picture.</summary>
/// <param name="Translation">The displacement of the top-left corner.</param>
/// <param name="Across">The extra displacement at the right edge.</param>
/// <param name="Down">The extra displacement at the bottom edge.</param>
/// <param name="CrossTerm">The additional displacement at the bottom-right corner.</param>
/// <param name="Precision">The accuracy of the transformed sample positions.</param>
/// <param name="Fill">How to fill samples outside the reference picture.</param>
/// <param name="FillColor">The component values used when <paramref name="Fill"/> selects a custom color.</param>
[System.Diagnostics.DebuggerDisplay("{Precision}, {Fill}, origin {Translation}")]
public readonly record struct H263ReferenceWarp(
    H263WarpOffset Translation,
    H263WarpOffset Across,
    H263WarpOffset Down,
    H263WarpOffset CrossTerm,
    H263WarpPrecision Precision,
    H263WarpFill Fill,
    H263WarpColor FillColor);
