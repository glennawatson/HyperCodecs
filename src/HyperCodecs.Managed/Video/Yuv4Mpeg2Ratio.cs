// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video;

/// <summary>An exact YUV4MPEG2 ratio. Zero for both terms denotes an unknown value.</summary>
/// <param name="Numerator">The positive numerator, or zero for an unknown value.</param>
/// <param name="Denominator">The positive denominator, or zero for an unknown value.</param>
[System.Diagnostics.DebuggerDisplay("Yuv4Mpeg2Ratio: {ToString(),nq}")]
public readonly record struct Yuv4Mpeg2Ratio(int Numerator, int Denominator);
