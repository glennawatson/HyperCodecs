// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The rolling cache layout for one resolution.</summary>
/// <param name="Bounds">The reference-grid bounds at this resolution.</param>
/// <param name="Width">The full sample width.</param>
/// <param name="LowWidth">The width of the left subband.</param>
/// <param name="Offset">The first slot of sample storage.</param>
/// <param name="TagOffset">The first slot of row ownership tags.</param>
/// <param name="Steps">The number of vertical lifts, or zero at a degenerate resolution.</param>
internal readonly record struct Jpeg2000WaveletRowsResolution(Jpeg2000Bounds Bounds, int Width, int LowWidth, int Offset, int TagOffset, int Steps);
