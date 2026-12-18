// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Where one interpolation pass reads its samples.</summary>
/// <param name="Start">The index of the first output's whole-sample position.</param>
/// <param name="SourceStride">The distance between source rows.</param>
/// <param name="Step">The distance between taps: 1 across a row, or the source stride down a column.</param>
/// <param name="Rows">The number of rows produced.</param>
internal readonly record struct Vp6TapPass(int Start, int SourceStride, int Step, int Rows);
