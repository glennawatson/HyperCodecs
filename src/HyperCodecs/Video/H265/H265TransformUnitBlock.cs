// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>One transform block of a colour component, with the intra mode that predicts it.</summary>
/// <param name="ComponentIndex">The colour component.</param>
/// <param name="X">The column of its first sample in its colour plane.</param>
/// <param name="Y">The row of its first sample in its colour plane.</param>
/// <param name="Log2Size">The base 2 logarithm of its side.</param>
/// <param name="Mode">The intra prediction mode.</param>
internal readonly record struct H265TransformUnitBlock(int ComponentIndex, int X, int Y, int Log2Size, int Mode);
