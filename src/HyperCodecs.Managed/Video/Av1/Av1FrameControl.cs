// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Av1;

/// <summary>Common frame controls signalled before reference selection.</summary>
/// <param name="OrderHint">This picture's order hint.</param>
/// <param name="Refresh">The mask of slots to update.</param>
/// <param name="Primary">The primary reference name, or seven for default state.</param>
/// <param name="SizeOverride">Whether frame dimensions may be supplied explicitly.</param>
/// <param name="ScreenTools">Whether the frame may use palette coding.</param>
/// <param name="IntegerMotion">Whether integer motion prediction is forced.</param>
/// <param name="UpdateCumulativeDistributionFunction">Whether the tile adapts cumulative probabilities.</param>
internal readonly record struct Av1FrameControl(int OrderHint, int Refresh, int Primary, bool SizeOverride, bool ScreenTools, bool IntegerMotion, bool UpdateCumulativeDistributionFunction);
