// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Specifies absolute clock readings for one access unit in decoding order.</summary>
/// <param name="PresentationTimestamp">The presentation time in 90 kHz ticks.</param>
/// <param name="DecodingTimestamp">The decoding time in 90 kHz ticks.</param>
/// <param name="ProgramClockReference">The first transport packet's clock reading in 27 MHz ticks.</param>
[System.Diagnostics.DebuggerDisplay("MpegTsAvcTiming: {ToString(),nq}")]
public readonly record struct MpegTsH264Timing(long PresentationTimestamp, long DecodingTimestamp, long ProgramClockReference);
