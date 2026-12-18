// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>A 4x4 luma block of some macroblock, and whether its samples can be used.</summary>
/// <param name="Address">The address of the macroblock the block is in.</param>
/// <param name="Row">The block's row in that macroblock.</param>
/// <param name="Column">The block's column in that macroblock.</param>
/// <param name="Available">Whether the block can be used.</param>
internal readonly record struct H264BlockReference(int Address, int Row, int Column, bool Available);
