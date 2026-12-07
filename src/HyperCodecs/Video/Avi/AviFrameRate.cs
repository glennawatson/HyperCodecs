// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Avi;

/// <summary>A rational video frame rate in frames per second.</summary>
/// <param name="Numerator">The positive rate numerator.</param>
/// <param name="Denominator">The positive rate denominator.</param>
[System.Diagnostics.DebuggerDisplay("AviFrameRate: {ToString(),nq}")]
public readonly record struct AviFrameRate(uint Numerator, uint Denominator);
