// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>The frame workspace and bounded entropy contexts for one tile.</summary>
/// <param name="picture">The picture being reconstructed.</param>
/// <param name="startColumn">The left edge of the tile in mode-info cells.</param>
/// <param name="coefficients">The lossless luma and chroma coefficient probabilities.</param>
/// <param name="skips">The skip probabilities.</param>
internal readonly ref struct Vp9TileContext(Vp9Picture picture, int startColumn, ReadOnlySpan<byte> coefficients, ReadOnlySpan<byte> skips)
{
    /// <summary>Gets the picture being reconstructed.</summary>
    internal Vp9Picture Picture { get; } = picture;

    /// <summary>Gets the mode-info column where neighbor availability begins.</summary>
    internal int StartColumn { get; } = startColumn;

    /// <summary>Gets the lossless luma and chroma coefficient probabilities.</summary>
    internal ReadOnlySpan<byte> Coefficients { get; } = coefficients;

    /// <summary>Gets the skip probabilities.</summary>
    internal ReadOnlySpan<byte> Skips { get; } = skips;
}
