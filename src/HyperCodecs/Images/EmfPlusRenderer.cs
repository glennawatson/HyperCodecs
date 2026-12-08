// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.EmfPlus;

namespace HyperCodecs.Images;

/// <summary>Renders solid rectangles, ellipses and full-frame ARGB32 bitmaps from EMF+ metafiles.</summary>
public static class EmfPlusRenderer
{
    /// <summary>Renders the EMF+ layer into a packed, top-down, straight-alpha RGBA8 viewport.</summary>
    /// <param name="source">The EMF file containing EMF+ comment records.</param>
    /// <param name="size">The viewport to which the metafile bounds are scaled.</param>
    /// <param name="destination">A separate output buffer with at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels record processing and rasterization.</param>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer cannot fit the viewport.</exception>
    /// <exception cref="ArgumentException">The output buffer overlaps the input.</exception>
    /// <exception cref="InvalidDataException">The metafile or viewport is invalid.</exception>
    /// <exception cref="NotSupportedException">The metafile uses unsupported graphics records or objects.</exception>
    public static void Render(ReadOnlySpan<byte> source, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var byteCount = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));

        var output = destination[..byteCount];
        if (source.Overlaps(output))
        {
            throw new ArgumentException("The EMF+ viewport overlaps the metafile.", nameof(destination));
        }

        EmfPlusMetafile.Render(source, size, output, cancellationToken);
    }
}
