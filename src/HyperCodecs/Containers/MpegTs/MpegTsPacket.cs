// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegTs;

/// <summary>One packet of a transport stream track: an access unit or audio frame of its elementary stream.</summary>
/// <param name="StreamOffset">The offset of the packet in its track's elementary stream.</param>
/// <param name="FileOffset">The file offset of the packet's first byte, which orders the packets of all tracks.</param>
/// <param name="Length">The packet's length in bytes.</param>
/// <param name="Track">The track the packet belongs to.</param>
/// <param name="Time">When the packet is shown or heard, in seconds.</param>
/// <param name="Duration">How long the packet lasts, in seconds.</param>
/// <param name="IsKey">Whether decoding can start at the packet.</param>
internal readonly record struct MpegTsPacket(long StreamOffset, long FileOffset, int Length, int Track, double Time, double Duration, bool IsKey);
