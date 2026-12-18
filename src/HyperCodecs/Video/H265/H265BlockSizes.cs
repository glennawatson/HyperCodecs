// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The sizes of the blocks a picture is divided into, as base 2 logarithms of their sides.</summary>
/// <param name="MinimumCodingBlockLog2">The smallest coding block.</param>
/// <param name="CodingTreeBlockLog2">The coding tree block, the largest coding block.</param>
/// <param name="MinimumTransformBlockLog2">The smallest transform block.</param>
/// <param name="MaximumTransformBlockLog2">The largest transform block.</param>
/// <param name="MaximumDepthInter">The most levels a transform tree may split below an inter coding block.</param>
/// <param name="MaximumDepthIntra">The most levels a transform tree may split below an intra coding block.</param>
[DebuggerDisplay("H265BlockSizes: {MinimumCodingBlockLog2}, {CodingTreeBlockLog2}")]
public readonly record struct H265BlockSizes(
    int MinimumCodingBlockLog2,
    int CodingTreeBlockLog2,
    int MinimumTransformBlockLog2,
    int MaximumTransformBlockLog2,
    int MaximumDepthInter,
    int MaximumDepthIntra);
