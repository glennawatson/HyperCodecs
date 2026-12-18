// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Rtp;

/// <summary>Describes the packet written and where to resume packetizing the frame.</summary>
/// <param name="BytesWritten">The length of the RTP packet, including its header.</param>
/// <param name="NextPixelOffset">The linear pixel offset to pass into the next call, or the pixel count when finished.</param>
/// <param name="IsLastPacket">Whether this packet closes the frame with its RTP marker bit set.</param>
[System.Diagnostics.DebuggerDisplay("RtpRawPacketResult: {ToString(),nq}")]
public readonly record struct RtpRawPacketResult(int BytesWritten, int NextPixelOffset, bool IsLastPacket);
