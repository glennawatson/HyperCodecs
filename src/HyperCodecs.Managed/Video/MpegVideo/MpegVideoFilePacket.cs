// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>A contiguous MPEG elementary-picture packet and its presentation timing.</summary>
/// <param name="Offset">The first byte of the packet, including leading headers.</param>
/// <param name="PictureOffset">The first byte of the picture start code.</param>
/// <param name="Length">The packet size in bytes.</param>
/// <param name="Time">The presentation time in seconds.</param>
/// <param name="Duration">The duration in seconds, including repeated fields.</param>
/// <param name="IsKey">Whether the packet is independently coded.</param>
/// <param name="HasSequenceHeader">Whether the packet supplies fresh decoder state for seeking.</param>
internal readonly record struct MpegVideoFilePacket(long Offset, long PictureOffset, int Length, double Time, double Duration, bool IsKey, bool HasSequenceHeader);
