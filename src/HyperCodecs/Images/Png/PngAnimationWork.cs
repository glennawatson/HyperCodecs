// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The reusable buffer limits for a replay ending at the requested frame.</summary>
/// <param name="Frames">The number of animation frames, or zero for a still image.</param>
/// <param name="Scratch">The largest row workspace needed for the replay, in bytes.</param>
internal readonly record struct PngAnimationWork(int Frames, int Scratch);
