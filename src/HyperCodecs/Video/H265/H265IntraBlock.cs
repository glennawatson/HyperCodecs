// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>A block to predict with intra prediction.</summary>
/// <param name="ComponentIndex">The colour component.</param>
/// <param name="X">The column of the block's first sample in its colour plane.</param>
/// <param name="Y">The row of the block's first sample in its colour plane.</param>
/// <param name="Log2Size">The base 2 logarithm of the block side.</param>
/// <param name="Mode">The intra prediction mode.</param>
/// <param name="Bypass">Whether the coding unit bypasses transform and quantisation.</param>
internal readonly record struct H265IntraBlock(int ComponentIndex, int X, int Y, int Log2Size, int Mode, bool Bypass);
