// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The adjacent vectors used to code motion differences as shown in Figure F.1.</summary>
/// <param name="Left">The left macroblock, with zero vectors at the left boundary or for intra coding.</param>
/// <param name="Above">The upper macroblock, or null when section 6.1.1 substitutes the left candidate.</param>
/// <param name="AboveRight">The upper right macroblock, or null when the left candidate is substituted.</param>
internal readonly record struct H263DifferentialNeighbours(H263LumaMotion Left, H263LumaMotion? Above, H263LumaMotion? AboveRight);
