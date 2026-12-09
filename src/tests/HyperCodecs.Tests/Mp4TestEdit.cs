// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One entry of an edit list.</summary>
/// <param name="Segment">The length of the edit in movie ticks.</param>
/// <param name="MediaTime">The start in the media in media ticks, or -1 for an empty edit.</param>
internal readonly record struct Mp4TestEdit(long Segment, long MediaTime);
