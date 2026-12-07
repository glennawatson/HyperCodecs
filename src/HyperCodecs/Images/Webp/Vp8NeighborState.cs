// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The mode and coefficient context buffers for a VP8 macroblock.</summary>
/// <param name="topModes">The incoming top intra modes.</param>
/// <param name="leftModes">The incoming left intra modes.</param>
/// <param name="topCoefficients">The top nonzero coefficient flags.</param>
/// <param name="leftCoefficients">The left nonzero coefficient flags.</param>
/// <param name="subblocks">The decoded 4x4 modes of the current macroblock.</param>
internal readonly ref struct Vp8NeighborState(
    Span<Vp8BlockMode> topModes,
    Span<Vp8BlockMode> leftModes,
    Span<byte> topCoefficients,
    Span<byte> leftCoefficients,
    Span<Vp8BlockMode> subblocks)
{
    /// <summary>Gets the top mode predictors.</summary>
    internal Span<Vp8BlockMode> TopModes { get; } = topModes;

    /// <summary>Gets the left mode predictors.</summary>
    internal Span<Vp8BlockMode> LeftModes { get; } = leftModes;

    /// <summary>Gets the top coefficient predictors.</summary>
    internal Span<byte> TopCoefficients { get; } = topCoefficients;

    /// <summary>Gets the left coefficient predictors.</summary>
    internal Span<byte> LeftCoefficients { get; } = leftCoefficients;

    /// <summary>Gets the current macroblock's coded subblock modes.</summary>
    internal Span<Vp8BlockMode> Subblocks { get; } = subblocks;
}
