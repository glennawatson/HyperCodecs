// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Changes the canvas around an image without resampling it: grows it with a background colour, cuts it down, or pads each edge, and
/// lays an image over a solid background. Only the pixels that change are written.
/// </summary>
public static class ImageCanvas
{
    /// <summary>Gives a frame a new canvas size, anchoring the image in it. Growing adds background; shrinking cuts the image.</summary>
    /// <param name="source">The source frame.</param>
    /// <param name="size">The new canvas size.</param>
    /// <param name="anchor">Where the image sits on the new canvas.</param>
    /// <param name="background">The colour of new canvas.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The new frame, which the caller disposes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive, or the anchor is unknown.</exception>
    public static ImageFrame Resize(ImageFrame source, ImageSize size, ImageAnchor anchor, ImageColor background, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ImageAnchors.Check(anchor);
        var x = ImageAnchors.Offset(size.Width - source.Size.Width, ImageAnchors.Column(anchor));
        var y = ImageAnchors.Offset(size.Height - source.Size.Height, ImageAnchors.Row(anchor));
        return Place(source, size, x, y, background, cancellationToken);
    }

    /// <summary>Adds pixels to each edge of a frame, or cuts them off where a thickness is negative.</summary>
    /// <param name="source">The source frame.</param>
    /// <param name="thickness">The pixels at each edge.</param>
    /// <param name="background">The colour of added pixels.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The new frame, which the caller disposes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The result would have no pixels.</exception>
    public static ImageFrame Pad(ImageFrame source, ImageThickness thickness, ImageColor background, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var width = (long)source.Size.Width + thickness.Left + thickness.Right;
        var height = (long)source.Size.Height + thickness.Top + thickness.Bottom;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width, nameof(thickness));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height, nameof(thickness));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, int.MaxValue, nameof(thickness));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, int.MaxValue, nameof(thickness));
        return Place(source, new((int)width, (int)height), thickness.Left, thickness.Top, background, cancellationToken);
    }

    /// <summary>Lays a frame over a solid colour, so every pixel takes on the colour where it is transparent.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="background">The colour beneath.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Flatten(ImageFrame frame, ImageColor background, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Flatten(frame.Pixels, frame.Layout, background, cancellationToken);
    }

    /// <summary>Lays a premultiplied buffer over a solid colour, leaving row padding alone.</summary>
    /// <param name="pixels">The pixels, changed in place.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="background">The colour beneath.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer.</exception>
    public static void Flatten(Span<byte> pixels, ImageBufferLayout layout, ImageColor background, CancellationToken cancellationToken)
    {
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        if (background.Alpha == 0)
        {
            return;
        }

        var word = background.PremultipliedWord;
        for (var row = 0; row < layout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CanvasRows.Under(FrameLayout.Row(pixels, layout, row), word);
        }
    }

    /// <summary>Fills every pixel outside a rectangle with a colour, as four bands, so the rectangle itself is not written.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="inner">The rectangle left alone, already inside the buffer, or empty to fill everything.</param>
    /// <param name="color">The colour.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void FillAround(Span<byte> pixels, ImageBufferLayout layout, ImageRectangle inner, ImageColor color, CancellationToken cancellationToken)
    {
        var (width, height) = layout.Size;
        if (inner.Width == 0 || inner.Height == 0)
        {
            ImageFill.Fill(pixels, layout, ImageRectangle.Cover(layout.Size), color, ImageBlendMode.Source, cancellationToken);
            return;
        }

        var bottom = inner.Y + inner.Height;
        ImageFill.Fill(pixels, layout, new(0, 0, width, inner.Y), color, ImageBlendMode.Source, cancellationToken);
        ImageFill.Fill(pixels, layout, new(0, bottom, width, height - bottom), color, ImageBlendMode.Source, cancellationToken);
        ImageFill.Fill(pixels, layout, new(0, inner.Y, inner.X, inner.Height), color, ImageBlendMode.Source, cancellationToken);
        var right = inner.X + inner.Width;
        ImageFill.Fill(pixels, layout, new(right, inner.Y, width - right, inner.Height), color, ImageBlendMode.Source, cancellationToken);
    }

    /// <summary>Copies a frame onto a new canvas at an offset, filling the rest with background.</summary>
    /// <param name="source">The source frame.</param>
    /// <param name="size">The canvas size.</param>
    /// <param name="x">The source's left edge on the canvas, which may be negative.</param>
    /// <param name="y">The source's top edge on the canvas, which may be negative.</param>
    /// <param name="background">The colour of uncovered canvas.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The new frame.</returns>
    private static ImageFrame Place(ImageFrame source, ImageSize size, int x, int y, ImageColor background, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = ImageFrame.CreateUninitialized(size);
        try
        {
            var covered = FrameArea.Clip(new(x, y, source.Size.Width, source.Size.Height), size);
            FillAround(result.Pixels, result.Layout, covered, background, cancellationToken);
            if (covered.Width > 0)
            {
                var from = source.GetArea(new(covered.X - x, covered.Y - y, covered.Width, covered.Height));
                var to = result.GetArea(covered);
                for (var row = 0; row < covered.Height; row++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    from.GetRow(row).CopyTo(to.GetRow(row));
                }
            }

            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }
}
