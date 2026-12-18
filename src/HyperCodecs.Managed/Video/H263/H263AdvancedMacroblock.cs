// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The syntax and known vectors of a macroblock being reconstructed with Annex F.</summary>
/// <param name="Position">The macroblock position.</param>
/// <param name="Syntax">The decoded mode and coded block flags.</param>
/// <param name="Quantizer">The current luma quantizer.</param>
/// <param name="Motion">The local luma vectors and intra flag.</param>
/// <param name="Neighbours">The left and upper motion vectors for overlap.</param>
internal readonly record struct H263AdvancedMacroblock(
    H263MacroblockPosition Position,
    H263Macroblock Syntax,
    int Quantizer,
    H263MotionFieldEntry Motion,
    H263MotionNeighbours Neighbours);
