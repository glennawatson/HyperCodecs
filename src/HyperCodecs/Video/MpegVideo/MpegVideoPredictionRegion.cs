// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The destination rectangle of a macroblock in one coded component plane.</summary>
/// <param name="Width">The full plane width.</param>
/// <param name="Height">The full plane height.</param>
/// <param name="Left">The first predicted column.</param>
/// <param name="Top">The first full-frame row of the macroblock.</param>
/// <param name="Columns">The number of predicted columns.</param>
/// <param name="Rows">The number of full-frame rows of the macroblock.</param>
internal readonly record struct MpegVideoPredictionRegion(int Width, int Height, int Left, int Top, int Columns, int Rows);
