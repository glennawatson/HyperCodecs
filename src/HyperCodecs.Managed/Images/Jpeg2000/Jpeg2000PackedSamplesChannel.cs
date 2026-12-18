// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The selected packed source channel.</summary>
/// <param name="Width">The width of the full image.</param>
/// <param name="Components">The raster's number of packed channels.</param>
/// <param name="Index">The zero-based component to load.</param>
/// <param name="Precision">The native unsigned sample depth.</param>
internal readonly record struct Jpeg2000PackedSamplesChannel(int Width, int Components, int Index, Jpeg2000SamplePrecision Precision);
