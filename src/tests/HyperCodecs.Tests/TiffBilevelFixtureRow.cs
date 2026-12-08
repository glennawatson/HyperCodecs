// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The position and wire representation of a generated segment row.</summary>
/// <param name="X">The column of the first pixel.</param>
/// <param name="Y">The row in the full raster.</param>
/// <param name="WhiteIsZero">Whether white is written as zero.</param>
/// <param name="LeastSignificantBitFirst">Whether samples start in the low bit.</param>
internal readonly record struct TiffBilevelFixtureRow(int X, int Y, bool WhiteIsZero, bool LeastSignificantBitFirst);
