// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Describes a single cell of the slice grid and its exact sample rectangle.</summary>
/// <param name="Column">The horizontal grid index.</param>
/// <param name="Row">The vertical grid index.</param>
/// <param name="X">The first sample column.</param>
/// <param name="Y">The first sample row.</param>
/// <param name="Width">The number of samples in each slice row.</param>
/// <param name="Height">The number of rows in the slice.</param>
internal readonly record struct Ffv1Slice(int Column, int Row, int X, int Y, int Width, int Height);
