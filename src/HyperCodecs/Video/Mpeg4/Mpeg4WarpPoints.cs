// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The warping point displacements a sprite picture codes (ISO/IEC 14496-2 section 6.2.5.2); unused points are zero.</summary>
/// <param name="FirstX">The horizontal displacement of the top left corner.</param>
/// <param name="FirstY">The vertical displacement of the top left corner.</param>
/// <param name="SecondX">The horizontal displacement of the top right corner.</param>
/// <param name="SecondY">The vertical displacement of the top right corner.</param>
/// <param name="ThirdX">The horizontal displacement of the bottom left corner.</param>
/// <param name="ThirdY">The vertical displacement of the bottom left corner.</param>
internal readonly record struct Mpeg4WarpPoints(int FirstX, int FirstY, int SecondX, int SecondY, int ThirdX, int ThirdY);
