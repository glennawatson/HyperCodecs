// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Avi;

/// <summary>One stream of an AVI file's header list.</summary>
/// <param name="Track">The track, whose index is its place among the exposed tracks, or <see langword="null"/> when the stream is not exposed.</param>
/// <param name="Timing">The stream's clock.</param>
internal readonly record struct AviStream(MediaTrack? Track, AviTiming Timing);
