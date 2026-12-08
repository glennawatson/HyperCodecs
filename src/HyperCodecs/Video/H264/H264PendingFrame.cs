// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>A decoded frame waiting to be output.</summary>
/// <param name="PictureOrderCount">The frame's picture order count.</param>
/// <param name="Frame">The frame.</param>
internal readonly record struct H264PendingFrame(int PictureOrderCount, VideoFrame Frame);
