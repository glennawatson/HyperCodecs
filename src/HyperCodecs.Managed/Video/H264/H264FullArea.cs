// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>A rectangle of samples inside a macroblock.</summary>
/// <param name="X">The column of the first sample.</param>
/// <param name="Y">The row of the first sample.</param>
/// <param name="Width">The width in samples.</param>
/// <param name="Height">The height in samples.</param>
internal readonly record struct H264FullArea(int X, int Y, int Width, int Height);
