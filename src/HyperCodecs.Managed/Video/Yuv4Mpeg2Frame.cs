// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video;

/// <summary>A frame of 8-bit BT.601 planes in top-down row-major order with no row padding.</summary>
/// <param name="y">The luma plane.</param>
/// <param name="chromaBlue">The blue-difference chroma plane, or empty for monochrome.</param>
/// <param name="chromaRed">The red-difference chroma plane, or empty for monochrome.</param>
/// <param name="alpha">The alpha plane, or empty if absent. A sample of 16 is transparent and 235 is opaque.</param>
[System.Diagnostics.DebuggerDisplay("Yuv4Mpeg2Frame: {Y}")]
public readonly ref struct Yuv4Mpeg2Frame(ReadOnlySpan<byte> y, ReadOnlySpan<byte> chromaBlue, ReadOnlySpan<byte> chromaRed, ReadOnlySpan<byte> alpha)
{
    /// <summary>Initializes a new instance of the <see cref="Yuv4Mpeg2Frame"/> struct without an alpha plane.</summary>
    /// <param name="y">The luma plane.</param>
    /// <param name="cb">The blue-difference chroma plane, or empty for monochrome.</param>
    /// <param name="cr">The red-difference chroma plane, or empty for monochrome.</param>
    public Yuv4Mpeg2Frame(ReadOnlySpan<byte> y, ReadOnlySpan<byte> cb, ReadOnlySpan<byte> cr)
        : this(y, cb, cr, [])
    {
    }

    /// <summary>Gets the luma plane.</summary>
    public ReadOnlySpan<byte> Y { get; } = y;

    /// <summary>Gets the blue-difference chroma plane.</summary>
    public ReadOnlySpan<byte> ChromaBlue { get; } = chromaBlue;

    /// <summary>Gets the red-difference chroma plane.</summary>
    public ReadOnlySpan<byte> ChromaRed { get; } = chromaRed;

    /// <summary>Gets the alpha plane when present.</summary>
    public ReadOnlySpan<byte> Alpha { get; } = alpha;
}
