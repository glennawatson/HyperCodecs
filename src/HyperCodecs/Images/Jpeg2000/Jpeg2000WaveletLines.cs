// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The traversal of parallel synthesis lines in one resolution rectangle.</summary>
/// <param name="LineStride">The distance between consecutive line starts.</param>
/// <param name="SampleStride">The distance between samples of the same line.</param>
/// <param name="Phase">The parity of the absolute coordinate of the line's first sample.</param>
internal readonly record struct Jpeg2000WaveletLines(int LineStride, int SampleStride, int Phase);
