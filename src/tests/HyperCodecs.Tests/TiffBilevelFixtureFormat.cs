// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The geometry and storage of a generated TIFF directory.</summary>
/// <param name="Width">The stored segment width.</param>
/// <param name="Height">The stored segment height.</param>
/// <param name="Tiled">Whether the segments are tiles.</param>
/// <param name="PackBits">Whether the segments contain PackBits literals.</param>
/// <param name="WhiteIsZero">Whether white is written as zero.</param>
/// <param name="LeastSignificantBitFirst">Whether samples start in the low bit.</param>
/// <param name="Segments">The number of strips or tiles.</param>
/// <param name="Offsets">The location of the offset array.</param>
/// <param name="Lengths">The location of the byte count array.</param>
internal readonly record struct TiffBilevelFixtureFormat(int Width, int Height, bool Tiled, bool PackBits, bool WhiteIsZero, bool LeastSignificantBitFirst, int Segments, int Offsets, int Lengths);
