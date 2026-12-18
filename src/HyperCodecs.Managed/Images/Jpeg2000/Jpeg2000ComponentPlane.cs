// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes a JPEG 2000 plane in the native sample buffer.</summary>
/// <param name="Size">The number of columns and rows after reduction. Either dimension can be zero.</param>
/// <param name="SampleOffset">The plane's start in the caller's sample span.</param>
/// <param name="Left">The first column in the reduced component grid.</param>
/// <param name="Top">The first row in the reduced component grid.</param>
/// <param name="HorizontalSampling">The SIZ horizontal sample spacing before reduction.</param>
/// <param name="VerticalSampling">The SIZ vertical sample spacing before reduction.</param>
/// <param name="Precision">The sample bit depth and signedness.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height} at sample {SampleOffset}")]
public readonly record struct Jpeg2000ComponentPlane(ImageSize Size, int SampleOffset, uint Left, uint Top, int HorizontalSampling, int VerticalSampling, Jpeg2000SamplePrecision Precision);
