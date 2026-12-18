// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The prediction and coefficient buffers for one macroblock component.</summary>
/// <param name="pixels">The reconstructed plane.</param>
/// <param name="region">The location of the macroblock component.</param>
/// <param name="coding">The coefficient plane and quantizers.</param>
/// <param name="top">The top coefficient contexts.</param>
/// <param name="left">The left coefficient contexts.</param>
/// <param name="constantCoefficients">The decoded Walsh average coefficients, empty when absent.</param>
/// <param name="modes">The individual luma subblock modes, empty when using macroblock prediction.</param>
internal readonly ref struct Vp8ResidualRegion(
    Span<byte> pixels,
    Vp8Block region,
    Vp8CoefficientCoding coding,
    Span<byte> top,
    Span<byte> left,
    ReadOnlySpan<short> constantCoefficients,
    ReadOnlySpan<Vp8BlockMode> modes)
{
    /// <summary>Gets the reconstructed plane.</summary>
    internal Span<byte> Pixels { get; } = pixels;

    /// <summary>Gets the location of the macroblock component.</summary>
    internal Vp8Block Region { get; } = region;

    /// <summary>Gets the coefficient plane and quantizers.</summary>
    internal Vp8CoefficientCoding Coding { get; } = coding;

    /// <summary>Gets the top coefficient contexts.</summary>
    internal Span<byte> Top { get; } = top;

    /// <summary>Gets the left coefficient contexts.</summary>
    internal Span<byte> Left { get; } = left;

    /// <summary>Gets the shared luma average coefficients, if present.</summary>
    internal ReadOnlySpan<short> AverageCoefficients { get; } = constantCoefficients;

    /// <summary>Gets the individual luma subblock modes, if present.</summary>
    internal ReadOnlySpan<Vp8BlockMode> Modes { get; } = modes;
}
