// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>What a test reads of one transport stream packet.</summary>
/// <param name="Track">The track.</param>
/// <param name="Time">The time in seconds.</param>
/// <param name="Duration">The duration in seconds.</param>
/// <param name="Length">The length in bytes.</param>
/// <param name="IsKey">Whether decoding can start at the packet.</param>
internal readonly record struct MpegTsTestPacket(int Track, double Time, double Duration, int Length, bool IsKey);
