// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The available source fields for one prediction direction.</summary>
/// <param name="Anchor">The external frame supplying reference fields.</param>
/// <param name="OtherField">An already-decoded first field of the current frame, when legal to reference.</param>
internal readonly record struct MpegVideoFieldReferences(VideoFrame? Anchor, VideoFrame? OtherField);
