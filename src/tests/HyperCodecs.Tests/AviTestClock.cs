// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The clock fields of a test AVI stream header.</summary>
/// <param name="Scale">The time scale.</param>
/// <param name="Rate">The rate.</param>
/// <param name="Start">The units before the first chunk.</param>
/// <param name="SampleSize">The bytes in a unit, or 0 when each chunk is one unit.</param>
internal sealed record AviTestClock(uint Scale, uint Rate, uint Start, uint SampleSize);
