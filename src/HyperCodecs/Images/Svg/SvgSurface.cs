// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The per-operation output and cancellation state.</summary>
/// <param name="size">The raster viewport dimensions.</param>
/// <param name="pixels">The caller-owned packed RGBA output.</param>
/// <param name="cancellationToken">Cancels rendering.</param>
internal readonly ref struct SvgSurface(ImageSize size, Span<byte> pixels, CancellationToken cancellationToken)
{
    /// <summary>Gets the raster viewport dimensions.</summary>
    internal ImageSize Size { get; } = size;

    /// <summary>Gets the caller's packed straight-alpha RGBA buffer.</summary>
    internal Span<byte> Pixels { get; } = pixels;

    /// <summary>Gets the token checked during rasterization.</summary>
    internal CancellationToken CancellationToken { get; } = cancellationToken;
}
