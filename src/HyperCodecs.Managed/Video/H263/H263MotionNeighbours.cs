// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The adjacent vectors that can contribute to Annex F overlapped prediction.</summary>
/// <param name="Left">The macroblock on the left, or null at an edge or beside an intra macroblock.</param>
/// <param name="Above">The macroblock directly above, or null when it cannot contribute.</param>
/// <param name="Right">The macroblock on the right, or null when it cannot contribute.</param>
internal readonly record struct H263MotionNeighbours(H263LumaMotion? Left, H263LumaMotion? Above, H263LumaMotion? Right);
