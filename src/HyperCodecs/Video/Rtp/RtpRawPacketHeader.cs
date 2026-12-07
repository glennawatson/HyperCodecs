// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Rtp;

/// <summary>Supplies the stream and sequence values for a raw video RTP packet.</summary>
/// <param name="SequenceNumber">The 32-bit extended sequence number; increment it for each packet, wrapping at 32 bits.</param>
/// <param name="SynchronizationSource">The RTP session's synchronization source identifier.</param>
/// <param name="PayloadType">The negotiated dynamic RTP payload type, from 96 through 127.</param>
[System.Diagnostics.DebuggerDisplay("RtpRawPacketHeader: {ToString(),nq}")]
public readonly record struct RtpRawPacketHeader(uint SequenceNumber, uint SynchronizationSource, byte PayloadType);
