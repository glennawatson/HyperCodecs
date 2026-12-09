// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>What a test writes in a program config element.</summary>
/// <param name="Front">The front elements.</param>
/// <param name="LowFrequency">The low frequency elements.</param>
/// <param name="Data">The associated data elements.</param>
/// <param name="Coupling">The coupling elements.</param>
/// <param name="Mixdowns">Whether the mono, stereo and matrix mixdown fields are present, in that order.</param>
/// <param name="Comment">The bytes of the comment.</param>
public sealed record AacProgramConfig(int Front, int LowFrequency, int Data, int Coupling, bool[] Mixdowns, int Comment);
