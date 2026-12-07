// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One generated image and mutation offsets.</summary>
/// <param name="Data">The encoded bytes.</param>
/// <param name="Expected">The exact native output.</param>
/// <param name="MainLength">The offset immediately following SIZ, COD and QCD.</param>
/// <param name="Markers">The PPM marker positions, or zero when PPT is used.</param>
internal sealed record Jpeg2000PackedHeaderInputSample(byte[] Data, int[] Expected, int MainLength, Jpeg2000PackedHeaderInputPositions Markers);
