// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Convolves premultiplied images in place with a kernel, following W3C Filter Effects' <c>feConvolveMatrix</c> with edge pixels
/// repeated outward. Working memory is one float row per kernel row, padded at each end, and one sum row, all from the shared pool.
/// </summary>
public static class ImageConvolution
{
    /// <summary>Convolves a frame.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="kernel">The kernel.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Apply(ImageFrame frame, ImageKernel kernel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Apply(frame.Pixels, frame.Layout, kernel, cancellationToken);
    }

    /// <summary>Convolves a premultiplied buffer in place, leaving row padding alone.</summary>
    /// <param name="pixels">The pixels, changed in place.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="kernel">The kernel.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer.</exception>
    public static void Apply(Span<byte> pixels, ImageBufferLayout layout, ImageKernel kernel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        var (width, height) = layout.Size;
        var reachDown = kernel.Height >> 1;
        var rowFloats = (width + kernel.Width - 1) * FramePixel.Bytes;
        var slots = ArrayPool<float>.Shared.Rent(checked(rowFloats * kernel.Height));
        var sum = ArrayPool<float>.Shared.Rent(width * FramePixel.Bytes);
        var straight = kernel.PreserveAlpha ? ArrayPool<byte>.Shared.Rent(width * FramePixel.Bytes) : [];
        try
        {
            var ring = new ConvolveRing(slots, rowFloats, kernel, straight);
            for (var row = -reachDown; row < reachDown; row++)
            {
                ConvolveRows.Load(pixels, layout, ring, row);
            }

            for (var row = 0; row < height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ConvolveRows.Load(pixels, layout, ring, row + reachDown);
                ConvolveRows.Sum(ring, row, sum.AsSpan(0, width * FramePixel.Bytes));
                ConvolveRows.Finish(sum.AsSpan(0, width * FramePixel.Bytes), kernel, FrameLayout.Row(pixels, layout, row));
            }
        }
        finally
        {
            ArrayPool<float>.Shared.Return(slots);
            ArrayPool<float>.Shared.Return(sum);
            if (straight.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(straight);
            }
        }
    }
}
