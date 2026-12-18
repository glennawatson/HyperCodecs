// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mp4;

/// <summary>The dimensions, clock and decoder configuration of a 3GP H.263 video track.</summary>
/// <param name="Width">The maximum coded luma width.</param>
/// <param name="Height">The maximum coded luma height.</param>
/// <param name="TimeScale">The number of track clock units in one second.</param>
/// <param name="Profile">The H.263 Annex X profile of the supplied pictures.</param>
/// <param name="Level">The H.263 Annex X level of the supplied pictures.</param>
[System.Diagnostics.DebuggerDisplay("{Width}x{Height}, profile {Profile}, level {Level}")]
public readonly record struct H263ThreeGpTrack(int Width, int Height, uint TimeScale, byte Profile, byte Level);
