// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>A correspondence between the elementary display order and the program presentation clock.</summary>
/// <param name="TimelineTime">Time in seconds derived from picture headers.</param>
/// <param name="ClockTicks">The unwrapped 90 kHz program clock of the same picture.</param>
internal readonly record struct MpegProgramPresentationAnchor(double TimelineTime, long ClockTicks);
