// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The initial coordinates and per-pixel steps of a transformed reference row.</summary>
/// <param name="Horizontal">The initial horizontal coordinate.</param>
/// <param name="Vertical">The initial vertical coordinate.</param>
/// <param name="HorizontalStep">The horizontal coordinate change per output sample.</param>
/// <param name="VerticalStep">The vertical coordinate change per output sample.</param>
internal readonly record struct H263WarpScanline(long Horizontal, long Vertical, long HorizontalStep, long VerticalStep);
