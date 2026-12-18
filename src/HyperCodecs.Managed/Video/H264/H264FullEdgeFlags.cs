// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>What kind of block edge the deblocking filter is looking at.</summary>
/// <param name="MacroblockEdge">Whether the edge is also the edge of a macroblock.</param>
/// <param name="Vertical">Whether the edge is vertical.</param>
/// <param name="Mixed">Whether the blocks are in neighbouring macroblock pairs of which one is a field pair and the other a frame pair.</param>
/// <param name="FieldMode">Whether the edge is filtered as an edge between fields.</param>
internal readonly record struct H264FullEdgeFlags(bool MacroblockEdge, bool Vertical, bool Mixed, bool FieldMode);
