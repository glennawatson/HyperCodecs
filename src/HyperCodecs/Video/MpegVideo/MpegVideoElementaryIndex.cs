// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The track, decode-order packet offsets and duration of a bare MPEG video stream.</summary>
/// <param name="Track">The elementary video track.</param>
/// <param name="Packets">The complete coded packets in stream order.</param>
/// <param name="Duration">The total presentation duration in seconds.</param>
internal readonly record struct MpegVideoElementaryIndex(MediaTrack Track, List<MpegVideoFilePacket> Packets, double Duration);
