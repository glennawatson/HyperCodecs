// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The fields of a test WAVEFORMATEX.</summary>
/// <param name="Tag">The format tag.</param>
/// <param name="Channels">The channels.</param>
/// <param name="SampleRate">The samples a second.</param>
/// <param name="BlockAlign">The bytes of one sample of every channel.</param>
/// <param name="Bits">The bits in a sample.</param>
internal sealed record AviTestSound(ushort Tag, ushort Channels, uint SampleRate, ushort BlockAlign, ushort Bits);
