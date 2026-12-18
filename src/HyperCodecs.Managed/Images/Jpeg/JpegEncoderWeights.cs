// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>A full-range JFIF colour conversion row in signed Q16 fixed point.</summary>
/// <param name="Red">The coefficient for red.</param>
/// <param name="Green">The coefficient for green.</param>
/// <param name="Blue">The coefficient for blue.</param>
/// <param name="Offset">The sample offset after the JPEG level shift.</param>
internal readonly record struct JpegEncoderWeights(int Red, int Green, int Blue, int Offset);
