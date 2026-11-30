// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.Mp4;

/// <summary>One entry of an edit list.</summary>
/// <param name="Segment">How long the edit lasts, in movie ticks.</param>
/// <param name="MediaTime">Where in the media the edit starts, in media ticks, or -1 for an edit that shows nothing.</param>
internal readonly record struct Mp4EditEntry(long Segment, long MediaTime);
