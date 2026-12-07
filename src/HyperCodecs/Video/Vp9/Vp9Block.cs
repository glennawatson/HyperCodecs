// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>The location and nominal size of a coded block in mode-info cells.</summary>
/// <param name="Row">The top cell.</param>
/// <param name="Column">The left cell.</param>
/// <param name="Width">The number of cells across.</param>
/// <param name="Height">The number of cells down.</param>
internal readonly record struct Vp9Block(int Row, int Column, int Width, int Height);
