// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Rtp;

/// <summary>Describes a progressive RGB8 frame for an RFC 4175 stream.</summary>
/// <param name="Width">The number of pixels in each scan line.</param>
/// <param name="Height">The number of scan lines in the frame.</param>
/// <param name="Timestamp">The frame's sampling time on the negotiated RTP clock, normally 90 kHz.</param>
[System.Diagnostics.DebuggerDisplay("RtpRawRedGreenBlue8Frame:{ToString(),nq}")]
public readonly record struct RtpRawRedGreenBlue8Frame(int Width, int Height, uint Timestamp);
