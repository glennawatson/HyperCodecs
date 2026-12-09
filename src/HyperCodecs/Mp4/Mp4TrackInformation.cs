// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Mp4;

/// <summary>What a track says about itself that fragments need: its number in the file, its timing and its default sample values.</summary>
/// <param name="Track">The track as the library describes it.</param>
/// <param name="TrackIdentifier">The number the file's fragments name the track by.</param>
/// <param name="Timing">How the track's ticks become seconds.</param>
/// <param name="DefaultDuration">The duration of a sample in ticks when a fragment does not say.</param>
/// <param name="DefaultSize">The size of a sample when a fragment does not say.</param>
/// <param name="DefaultFlags">The flags of a sample when a fragment does not say.</param>
[DebuggerDisplay("Mp4TrackInfo: track {TrackIdentifier} {Track.Codec}")]
internal sealed record Mp4TrackInformation(MediaTrack Track, int TrackIdentifier, Mp4Timing Timing, int DefaultDuration, int DefaultSize, int DefaultFlags);
