// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The position, dimensions, and quantization of a coded test slice.</summary>
/// <param name="Column">The macroblock column.</param>
/// <param name="Row">The macroblock row.</param>
/// <param name="Macroblocks">The number of macroblocks.</param>
/// <param name="Scale">The reconstructed quantization scale.</param>
internal readonly record struct ProResTestSlice(int Column, int Row, int Macroblocks, int Scale);
