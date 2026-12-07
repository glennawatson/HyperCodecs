// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The coded surfaces available as the two prediction references for a picture.</summary>
/// <param name="Forward">The past reference, when available.</param>
/// <param name="Backward">The future reference, when available.</param>
/// <param name="OtherField">The first field of the frame when predicting its second P-field.</param>
internal readonly record struct MpegVideoReferences(VideoFrame? Forward, VideoFrame? Backward, VideoFrame? OtherField);
