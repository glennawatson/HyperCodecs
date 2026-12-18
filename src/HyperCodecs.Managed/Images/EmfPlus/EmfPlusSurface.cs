// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Writes aliased solid fills into a caller-owned RGBA viewport.</summary>
/// <param name="pixels">The tightly packed destination pixels.</param>
/// <param name="size">The destination dimensions.</param>
/// <param name="viewport">The device-to-output coordinate mapping.</param>
internal readonly ref struct EmfPlusSurface(Span<uint> pixels, ImageSize size, Matrix3x2 viewport)
{
    /// <summary>The distance from a pixel boundary to its sample point.</summary>
    internal const float PixelCenter = 0.5F;

    /// <summary>The largest affine scanline segment rendered between cancellation checks.</summary>
    private const int ScanlineChunk = 4096;

    /// <summary>The packed output pixels.</summary>
    private readonly Span<uint> _pixels = pixels;

    /// <summary>Replaces the destination with one color, regardless of the world transform.</summary>
    /// <param name="alphaRedGreenBlue">The EMF+ background color.</param>
    /// <param name="cancellationToken">Cancels row writes.</param>
    internal void Clear(uint alphaRedGreenBlue, CancellationToken cancellationToken)
    {
        var nativeColor = EmfPlusColor.ToOtherByteOrder(EmfPlusColor.ToRedGreenBlueAlpha(alphaRedGreenBlue));
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _pixels.Slice(y * size.Width, size.Width).Fill(nativeColor);
        }
    }

    /// <summary>Copies a bitmap drawn over the full device frame into the scaled viewport.</summary>
    /// <param name="source">The top-down bitmap in straight-alpha BGRA order.</param>
    /// <param name="bitmap">The bitmap dimensions in device units.</param>
    /// <param name="cancellationToken">Cancels during pixel copying.</param>
    /// <exception cref="NotSupportedException">The bitmap does not occupy the full EMF device bounds.</exception>
    internal void CopyBitmap(ReadOnlySpan<byte> source, ImageSize bitmap, CancellationToken cancellationToken)
    {
        var expected = Matrix3x2.CreateScale((float)size.Width / bitmap.Width, (float)size.Height / bitmap.Height);
        if (viewport != expected)
        {
            throw new NotSupportedException("The EMF+ bitmap does not cover the full EMF frame.");
        }

        EmfPlusBitmapCopy.Copy(source, bitmap, MemoryMarshal.AsBytes(_pixels), size, cancellationToken);
    }

    /// <summary>Fills a transformed rectangle or the ellipse inscribed in it.</summary>
    /// <param name="rectangle">The shape bounds in world space.</param>
    /// <param name="worldToDevice">The current world-to-device transform.</param>
    /// <param name="paint">The fill color, shape type and compositing mode.</param>
    /// <param name="cancellationToken">Cancels rasterization.</param>
    internal void Fill(EmfPlusRectangle rectangle, Matrix3x2 worldToDevice, EmfPlusPaint paint, CancellationToken cancellationToken)
    {
        if (rectangle.IsEmpty || paint.IsTransparent)
        {
            return;
        }

        var transform = worldToDevice * viewport;
        var solidRows = paint.CanWriteSolid && IsPositiveAxisAligned(transform);
        var bounds = GetPixelBounds(rectangle, transform, solidRows);
        if (bounds.IsEmpty)
        {
            return;
        }

        if (solidRows)
        {
            FillRows(bounds, paint.RedGreenBlueAlpha, cancellationToken);
        }
        else if (Matrix3x2.Invert(transform, out var inverse))
        {
            PaintShape(bounds, rectangle, inverse, paint, cancellationToken);
        }
    }

    /// <summary>Checks whether transformed rectangle bounds describe the exact covered region.</summary>
    /// <param name="transform">The world-to-output transform.</param>
    /// <returns>Whether both axes have positive scale and no cross-component.</returns>
    private static bool IsPositiveAxisAligned(Matrix3x2 transform) =>
        transform.M12 == 0 && transform.M21 == 0 && transform.M11 > 0 && transform.M22 > 0;

    /// <summary>Tests whether both coordinates can be used as pixel boundaries.</summary>
    /// <param name="point">The transformed point.</param>
    /// <returns>Whether both coordinates are finite.</returns>
    private static bool IsFinite(Vector2 point) => float.IsFinite(point.X) && float.IsFinite(point.Y);

    /// <summary>Converts a boundary to a clipped pixel index using pixel-center sampling.</summary>
    /// <param name="coordinate">A boundary of transformed geometry.</param>
    /// <param name="limit">The width or height of the destination.</param>
    /// <param name="includeEnd">Whether the index must be after a covered boundary center.</param>
    /// <returns>The clipped pixel index.</returns>
    private static int ClampPixelBoundary(float coordinate, int limit, bool includeEnd)
    {
        var boundary = (double)coordinate - PixelCenter;
        var index = includeEnd ? Math.Floor(boundary) + 1 : Math.Ceiling(boundary);
        return (int)Math.Clamp(index, 0, limit);
    }

    /// <summary>Computes a surface-clipped pixel bounding box for the transformed rectangle.</summary>
    /// <param name="rectangle">The shape bounds in world space.</param>
    /// <param name="transform">The world-to-output transform.</param>
    /// <param name="solidRows">Whether right and bottom boundaries are definitely excluded.</param>
    /// <returns>The candidate range of pixel centers.</returns>
    /// <exception cref="InvalidDataException">The transformed coordinates are not finite.</exception>
    private EmfPlusPixelBounds GetPixelBounds(EmfPlusRectangle rectangle, Matrix3x2 transform, bool solidRows)
    {
        var first = Vector2.Transform(new(rectangle.Left, rectangle.Top), transform);
        var second = Vector2.Transform(new(rectangle.Right, rectangle.Top), transform);
        var third = Vector2.Transform(new(rectangle.Left, rectangle.Bottom), transform);
        var fourth = Vector2.Transform(new(rectangle.Right, rectangle.Bottom), transform);
        if (!IsFinite(first) || !IsFinite(second) || !IsFinite(third) || !IsFinite(fourth))
        {
            throw new InvalidDataException("The transformed EMF+ rectangle is not finite.");
        }

        var minimum = Vector2.Min(Vector2.Min(first, second), Vector2.Min(third, fourth));
        var maximum = Vector2.Max(Vector2.Max(first, second), Vector2.Max(third, fourth));

        // Reflection or rotation can move an included world-space edge to the right or bottom.
        return new(
            ClampPixelBoundary(minimum.X, size.Width, includeEnd: false),
            ClampPixelBoundary(minimum.Y, size.Height, includeEnd: false),
            ClampPixelBoundary(maximum.X, size.Width, includeEnd: !solidRows),
            ClampPixelBoundary(maximum.Y, size.Height, includeEnd: !solidRows));
    }

    /// <summary>Writes a solid rectangle without testing individual pixels.</summary>
    /// <param name="bounds">The clipped area to fill.</param>
    /// <param name="redGreenBlueAlpha">The logical source pixel.</param>
    /// <param name="cancellationToken">Cancels row writes.</param>
    private void FillRows(EmfPlusPixelBounds bounds, uint redGreenBlueAlpha, CancellationToken cancellationToken)
    {
        var nativeColor = EmfPlusColor.ToOtherByteOrder(redGreenBlueAlpha);
        for (var y = bounds.Top; y < bounds.Bottom; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _pixels.Slice((y * size.Width) + bounds.Left, bounds.Right - bounds.Left).Fill(nativeColor);
        }
    }

    /// <summary>Samples a shape by mapping output pixel centers back to world space.</summary>
    /// <param name="bounds">The clipped candidate range.</param>
    /// <param name="rectangle">The shape bounds in world space.</param>
    /// <param name="outputToWorld">The inverse viewport and world transform.</param>
    /// <param name="paint">The shape, color and compositing rule.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    private void PaintShape(EmfPlusPixelBounds bounds, EmfPlusRectangle rectangle, Matrix3x2 outputToWorld, EmfPlusPaint paint, CancellationToken cancellationToken)
    {
        for (var y = bounds.Top; y < bounds.Bottom; y++)
        {
            var row = _pixels.Slice((y * size.Width) + bounds.Left, bounds.Right - bounds.Left);
            for (var offset = 0; offset < row.Length; offset += ScanlineChunk)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var width = Math.Min(row.Length - offset, ScanlineChunk);
                EmfPlusScanline.Paint(row.Slice(offset, width), bounds.Left + offset, y, rectangle, outputToWorld, paint);
            }
        }
    }
}
