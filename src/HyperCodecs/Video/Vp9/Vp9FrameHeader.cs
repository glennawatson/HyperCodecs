// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>VP9 section 6.2 frame fields used by lossless reconstruction.</summary>
/// <param name="Width">Coded luma width.</param>
/// <param name="Height">Coded luma height.</param>
/// <param name="HeaderBytes">Byte length of the uncompressed header.</param>
/// <param name="ProbabilityBytes">Byte length of the compressed header.</param>
/// <param name="TileColumnBits">Base-two logarithm of the tile column count.</param>
/// <param name="TileRowBits">Base-two logarithm of the tile row count.</param>
/// <param name="Show">Whether the decoded frame is displayed.</param>
/// <param name="Existing">Whether the packet displays a reference instead of carrying a new frame.</param>
internal readonly record struct Vp9FrameHeader(
    int Width,
    int Height,
    int HeaderBytes,
    int ProbabilityBytes,
    int TileColumnBits,
    int TileRowBits,
    bool Show,
    bool Existing)
{
    /// <summary>Gets the horizontal chroma subsampling shift.</summary>
    internal byte HorizontalChromaShift { get; init; }

    /// <summary>Gets the vertical chroma subsampling shift.</summary>
    internal byte VerticalChromaShift { get; init; }
}
