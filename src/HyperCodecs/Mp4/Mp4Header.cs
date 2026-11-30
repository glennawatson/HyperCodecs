// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.Mp4;

/// <summary>The time scale and duration of a movie or media header.</summary>
/// <param name="Scale">The ticks in a second.</param>
/// <param name="Duration">The duration in ticks.</param>
internal readonly record struct Mp4Header(long Scale, long Duration);
