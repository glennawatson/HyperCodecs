// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Copies a rectangle of four-byte pixels into an upright image, undoing the turn or mirror an <see cref="ExifOrientation"/> describes.
/// It also crops, flips and turns by quarter turns: <see cref="ExifOrientation.TopRight"/> mirrors left to right,
/// <see cref="ExifOrientation.BottomLeft"/> mirrors top to bottom, <see cref="ExifOrientation.RightTop"/> turns a quarter clockwise,
/// <see cref="ExifOrientation.BottomRight"/> a half turn, and <see cref="ExifOrientation.LeftBottom"/> a quarter anticlockwise.
/// </summary>
public static class ImageReorient
{
    /// <summary>Gets the size of the upright result for an area.</summary>
    /// <param name="area">The source area's size.</param>
    /// <param name="orientation">How the stored pixels are turned or mirrored.</param>
    /// <returns>The result's size, with width and height swapped for quarter turns.</returns>
    public static ImageSize GetSize(ImageSize area, ExifOrientation orientation) =>
        orientation is ExifOrientation.LeftTop or ExifOrientation.RightTop or ExifOrientation.RightBottom or ExifOrientation.LeftBottom
            ? new(area.Height, area.Width)
            : area;

    /// <summary>Copies an area of a frame into a new upright frame.</summary>
    /// <param name="source">The source frame.</param>
    /// <param name="area">The area to copy, inside the frame.</param>
    /// <param name="orientation">How the stored pixels are turned or mirrored. <see cref="ExifOrientation.None"/> copies unchanged.</param>
    /// <param name="cancellationToken">Cancels between rows or tiles.</param>
    /// <returns>The new frame, which the caller disposes.</returns>
    public static ImageFrame ToFrame(ImageFrame source, ImageRectangle area, ExifOrientation orientation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        CheckArea(area, source.Size);
        var result = ImageFrame.CreateUninitialized(GetSize(new(area.Width, area.Height), orientation));
        try
        {
            Copy(source.Pixels, source.Layout, area, orientation, result.Pixels, result.Layout, cancellationToken);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>Copies an area of a buffer into a caller's buffer, upright.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="sourceLayout">The source dimensions and row pitch.</param>
    /// <param name="area">The area to copy, inside the source.</param>
    /// <param name="orientation">How the stored pixels are turned or mirrored. <see cref="ExifOrientation.None"/> copies unchanged.</param>
    /// <param name="destination">The destination pixels. It must not overlap the source.</param>
    /// <param name="destinationLayout">The destination layout, whose size must be <see cref="GetSize"/> of the area.</param>
    /// <param name="cancellationToken">Cancels between rows or tiles.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A layout does not fit its buffer or has a row pitch that is not whole pixels, the area is outside the source, the sizes differ, or the orientation is unknown.
    /// </exception>
    /// <exception cref="ArgumentException">The buffers overlap.</exception>
    public static void Copy(
        ReadOnlySpan<byte> source,
        ImageBufferLayout sourceLayout,
        ImageRectangle area,
        ExifOrientation orientation,
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FrameLayout.Validate(sourceLayout, source.Length, nameof(source));
        FrameLayout.Validate(destinationLayout, destination.Length, nameof(destination));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)orientation, (uint)ExifOrientation.LeftBottom, nameof(orientation));
        CheckArea(area, sourceLayout.Size);
        ArgumentOutOfRangeException.ThrowIfNotEqual(destinationLayout.Size, GetSize(new(area.Width, area.Height), orientation), nameof(destinationLayout));
        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The destination must not overlap the source.", nameof(destination));
        }

        CheckWholePixels(sourceLayout, nameof(sourceLayout));
        CheckWholePixels(destinationLayout, nameof(destinationLayout));
        ReorientRows.Copy(
            MemoryMarshal.Cast<byte, uint>(source),
            MemoryMarshal.Cast<byte, uint>(destination),
            destinationLayout,
            ReorientSteps.For(area, sourceLayout.Stride / FramePixel.Bytes, orientation),
            cancellationToken);
    }

    /// <summary>Throws unless a layout's rows start on whole pixels, so pixels can be read as 32-bit words.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="name">The argument name.</param>
    /// <exception cref="ArgumentOutOfRangeException">The row pitch is not a multiple of four bytes.</exception>
    private static void CheckWholePixels(ImageBufferLayout layout, string name)
    {
        if (layout.Stride % FramePixel.Bytes != 0)
        {
            throw new ArgumentOutOfRangeException(name, layout.Stride, "The row pitch must be a whole number of pixels.");
        }
    }

    /// <summary>Throws unless an area is non-empty and lies inside an image.</summary>
    /// <param name="area">The area.</param>
    /// <param name="size">The image size.</param>
    /// <exception cref="ArgumentOutOfRangeException">The area is empty or runs outside the image.</exception>
    private static void CheckArea(ImageRectangle area, ImageSize size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(area.X, nameof(area));
        ArgumentOutOfRangeException.ThrowIfNegative(area.Y, nameof(area));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(area.Width, nameof(area));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(area.Height, nameof(area));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)area.X + area.Width, size.Width, nameof(area));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)area.Y + area.Height, size.Height, nameof(area));
    }
}
