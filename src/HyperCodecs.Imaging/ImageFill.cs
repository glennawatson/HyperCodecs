// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Fills a rectangle of premultiplied pixels with one colour.</summary>
public static class ImageFill
{
    /// <summary>Fills part of a frame.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="area">The rectangle to fill. The part outside the frame is ignored.</param>
    /// <param name="color">The straight colour.</param>
    /// <param name="blend">How the colour combines with the pixels already there.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Fill(ImageFrame frame, ImageRectangle area, ImageColor color, ImageBlendMode blend, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Fill(frame.Pixels, frame.Layout, area, color, blend, cancellationToken);
    }

    /// <summary>Fills part of a premultiplied buffer, leaving row padding and every pixel outside the rectangle alone.</summary>
    /// <param name="pixels">The premultiplied RGBA pixels, changed in place.</param>
    /// <param name="layout">The buffer's dimensions and row pitch.</param>
    /// <param name="area">The rectangle to fill. The part outside the buffer is ignored.</param>
    /// <param name="color">The straight colour.</param>
    /// <param name="blend">How the colour combines with the pixels already there.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or the blend mode is unknown.</exception>
    public static void Fill(Span<byte> pixels, ImageBufferLayout layout, ImageRectangle area, ImageColor color, ImageBlendMode blend, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        var mode = FillRows.Choose(blend, color.Alpha);
        var bounds = FrameArea.Clip(area, layout.Size);
        if (mode == FillMode.Nothing || bounds.Width == 0 || bounds.Height == 0)
        {
            return;
        }

        var word = color.PremultipliedWord;
        for (var row = bounds.Y; row < bounds.Y + bounds.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var span = pixels.Slice((row * layout.Stride) + (bounds.X * FramePixel.Bytes), bounds.Width * FramePixel.Bytes);
            FillRows.Apply(mode, MemoryMarshal.Cast<byte, uint>(span), word);
        }
    }
}
