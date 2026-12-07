// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Icc;

/// <summary>One row of straight, packed ICC device samples and optional separate opacity.</summary>
[DebuggerDisplay("{PixelCount} pixels, {BitsPerComponent} bits per component")]
public readonly ref struct IccPackedRow
{
    /// <summary>Initializes a new instance of the <see cref="IccPackedRow"/> struct with unit ranges and full opacity.</summary>
    /// <param name="samples">Interleaved component samples, most significant bits first.</param>
    /// <param name="pixelCount">The number of pixels, excluding end-of-row padding.</param>
    /// <param name="bitsPerComponent">The width of each sample: 1, 2, 4, 8 or 16 bits.</param>
    public IccPackedRow(ReadOnlySpan<byte> samples, int pixelCount, int bitsPerComponent)
        : this(samples, pixelCount, bitsPerComponent, [], [])
    {
    }

    /// <summary>Initializes a new instance of the <see cref="IccPackedRow"/> struct with optional decode and opacity.</summary>
    /// <param name="samples">Interleaved component samples, most significant bits first.</param>
    /// <param name="pixelCount">The number of pixels, excluding end-of-row padding.</param>
    /// <param name="bitsPerComponent">The width of each sample: 1, 2, 4, 8 or 16 bits.</param>
    /// <param name="decode">The two normalized device endpoints for each component in profile order, or empty for zero to one.</param>
    /// <param name="opacity">One straight alpha byte per pixel, or empty for full opacity.</param>
    public IccPackedRow(ReadOnlySpan<byte> samples, int pixelCount, int bitsPerComponent, ReadOnlySpan<float> decode, ReadOnlySpan<byte> opacity)
    {
        Samples = samples;
        PixelCount = pixelCount;
        BitsPerComponent = bitsPerComponent;
        Decode = decode;
        Opacity = opacity;
    }

    /// <summary>Gets the interleaved device samples in high-bit-first order, with 16-bit words stored big-endian.</summary>
    public ReadOnlySpan<byte> Samples { get; }

    /// <summary>Gets the number of pixels before row padding.</summary>
    public int PixelCount { get; }

    /// <summary>Gets the width of one unsigned component sample.</summary>
    public int BitsPerComponent { get; }

    /// <summary>Gets the start and end device values for each component, or an empty span for unit ranges.</summary>
    public ReadOnlySpan<float> Decode { get; }

    /// <summary>Gets the separate opacity bytes, or an empty span for an opaque row.</summary>
    public ReadOnlySpan<byte> Opacity { get; }
}
