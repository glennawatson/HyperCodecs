// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes a reconstructed JPEG 2000 image with independently sampled component planes.</summary>
/// <param name="Size">The image dimensions in the reduced reference grid.</param>
/// <param name="Components">The number of component planes.</param>
/// <param name="SampleCount">The number of integer slots needed for all the native samples.</param>
/// <param name="Left">The first column in the reduced reference grid.</param>
/// <param name="Top">The first row in the reduced reference grid.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height}, {Components} planes")]
public readonly record struct Jpeg2000PlanarInformation(ImageSize Size, int Components, int SampleCount, uint Left, uint Top);
