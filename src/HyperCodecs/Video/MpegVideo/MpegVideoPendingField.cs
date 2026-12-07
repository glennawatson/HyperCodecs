// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The first coded field of a frame, waiting for the opposite field.</summary>
/// <param name="Coded">The surface with the decoded first field.</param>
/// <param name="Plan">The headers of the first field.</param>
/// <param name="Time">The presentation timestamp of the frame.</param>
internal readonly record struct MpegVideoPendingField(VideoFrame Coded, MpegVideoSlicePlan Plan, double Time);
