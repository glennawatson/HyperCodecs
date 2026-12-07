// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Borrowed context and planar storage for a macroblock reconstruction.</summary>
/// <param name="picture">The current decoder's retained workspace.</param>
/// <param name="planes">The padded luma and chroma reconstruction planes.</param>
/// <param name="block">The current reconstruction rectangle and plane stride.</param>
/// <param name="context">The intra and coefficient contexts on the macroblock boundaries.</param>
/// <param name="motionNeighbors">The motion modes of the adjacent macroblocks.</param>
/// <param name="motionEdges">The split vectors along the adjacent macroblock edges.</param>
internal readonly ref struct Vp8MacroblockInput(
    Vp8VideoPicture picture,
    Vp8Planes planes,
    Vp8Block block,
    Vp8NeighborState context,
    Vp8MotionNeighbors motionNeighbors,
    Vp8MotionEdges motionEdges)
{
    /// <summary>Gets the workspace owned by the current decoder.</summary>
    internal Vp8VideoPicture Picture { get; } = picture;

    /// <summary>Gets the padded reconstruction planes.</summary>
    internal Vp8Planes Planes { get; } = planes;

    /// <summary>Gets the output macroblock coordinates and stride.</summary>
    internal Vp8Block Block { get; } = block;

    /// <summary>Gets the previously decoded intra and coefficient contexts.</summary>
    internal Vp8NeighborState Context { get; } = context;

    /// <summary>Gets the neighboring macroblocks' motion modes.</summary>
    internal Vp8MotionNeighbors MotionNeighbors { get; } = motionNeighbors;

    /// <summary>Gets the neighboring vectors used by split motion prediction.</summary>
    internal Vp8MotionEdges MotionEdges { get; } = motionEdges;
}
