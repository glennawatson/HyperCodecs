// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One packet read from a container, copied so it can be kept.</summary>
/// <param name="Track">The track number.</param>
/// <param name="Time">The presentation time in seconds.</param>
/// <param name="Duration">The duration in seconds.</param>
/// <param name="IsKey">Whether decoding can start at the packet.</param>
/// <param name="Data">The packet's bytes.</param>
internal sealed record AsfTestRead(int Track, double Time, double Duration, bool IsKey, byte[] Data);
