// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A packet read back from a test AVI file.</summary>
/// <param name="Track">The track.</param>
/// <param name="Time">The time in seconds.</param>
/// <param name="Duration">The duration in seconds.</param>
/// <param name="Length">The bytes of data.</param>
/// <param name="IsKey">Whether the packet is a key frame.</param>
/// <param name="First">The first byte of data, which tells the test chunks apart.</param>
internal sealed record AviTestPacket(int Track, double Time, double Duration, int Length, bool IsKey, byte First);
