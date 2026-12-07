// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers;

/// <summary>The fixed-length wire values for a sample representation.</summary>
/// <param name="Tag">The WAVE format tag.</param>
/// <param name="Bits">The bits in one sample.</param>
internal readonly record struct WaveFileHeaderSampleCoding(ushort Tag, ushort Bits);
