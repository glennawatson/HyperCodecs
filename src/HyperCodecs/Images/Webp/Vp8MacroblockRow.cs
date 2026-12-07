// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The input prediction contexts and filter output for one macroblock row.</summary>
/// <param name="top">The prediction contexts shared with the preceding row.</param>
/// <param name="filterBlocks">The filter metadata outputs, empty when filtering is disabled.</param>
/// <param name="y">The first luma row of the macroblock row.</param>
internal readonly ref struct Vp8MacroblockRow(Span<byte> top, Span<Vp8LoopFilterBlock> filterBlocks, int y)
{
    /// <summary>Gets the top contexts carried across macroblock rows.</summary>
    internal Span<byte> Top { get; } = top;

    /// <summary>Gets the optional output metadata for the loop filter.</summary>
    internal Span<Vp8LoopFilterBlock> FilterBlocks { get; } = filterBlocks;

    /// <summary>Gets the first luma row of this macroblock row.</summary>
    internal int Y { get; } = y;
}
