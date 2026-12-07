// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The prediction type and transmitted motion-vector range codes of one picture.</summary>
/// <param name="Type">The type of picture prediction.</param>
/// <param name="TemporalReference">The frame number within the group of pictures.</param>
/// <param name="Forward">The active range codes for forward vectors.</param>
/// <param name="Backward">The active range codes for backward vectors.</param>
internal readonly record struct MpegVideoPictureHeader(MpegVideoPictureType Type, int TemporalReference, MpegVideoVectorCode Forward, MpegVideoVectorCode Backward);
