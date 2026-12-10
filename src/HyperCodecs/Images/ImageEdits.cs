// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images;

/// <summary>Crops, mirrors, rotates and resizes packed images.</summary>
public static class ImageEdits
{
    /// <summary>The source rows in a quarter-turn tile.</summary>
    private const int TurnTileRows = 64;

    /// <summary>The source columns in a quarter-turn tile.</summary>
    private const int TurnTileColumns = 32;

    /// <summary>
    /// The largest image, in bytes, turned a source row at a time within each tile. <c>ImageEditsBenchmarks</c> measured row order
    /// fastest at 257 pixels square (264 KB: 23 µs against 29 µs), and destination-row order fastest at 1024 square (4 MB: 0.68 ms
    /// against 1.85 ms), where rows 4 KB apart evict each other.
    /// </summary>
    private const int SmallTurnBytes = 1 << 20;

    /// <summary>Copies a rectangular part of an image.</summary>
    /// <param name="source">The image to crop.</param>
    /// <param name="x">The left edge, in pixels.</param>
    /// <param name="y">The top edge, in pixels.</param>
    /// <param name="size">The crop's width and height.</param>
    /// <param name="cancellationToken">Cancels row copying.</param>
    /// <returns>The cropped image.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The crop lies outside the image.</exception>
    public static RedGreenBlueAlphaImage Crop(RedGreenBlueAlphaImage source, int x, int y, ImageSize size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var area = new ImageRectangle(x, y, size.Width, size.Height);
        ImageEditBuffers.CheckCrop(source.Size, area);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Size == size)
        {
            return source;
        }

        var output = GC.AllocateUninitializedArray<byte>(size.RedGreenBlueAlphaByteCount);
        Crop(source.Pixels.Span, source.Size, area, output, cancellationToken);
        return new(size, output);
    }

    /// <summary>Copies a rectangular part of packed RGBA pixels into a caller's buffer, allocating nothing.</summary>
    /// <param name="pixels">The tightly packed source.</param>
    /// <param name="size">The source size.</param>
    /// <param name="area">The part to copy, inside the source.</param>
    /// <param name="destination">The output, at least four bytes per pixel of the area, separate from the source.</param>
    /// <param name="cancellationToken">Cancels row copying.</param>
    /// <exception cref="ArgumentOutOfRangeException">The area reaches outside the image, a length is wrong, or the buffers overlap.</exception>
    public static void Crop(ReadOnlySpan<byte> pixels, ImageSize size, ImageRectangle area, Span<byte> destination, CancellationToken cancellationToken)
    {
        ImageEditBuffers.CheckCrop(size, area);
        ImageEditBuffers.Check(pixels, size, destination, new(area.Width, area.Height));
        var sourceStride = size.Width * ImageSize.PixelBytes;
        var rowBytes = area.Width * ImageSize.PixelBytes;
        var offset = (area.Y * sourceStride) + (area.X * ImageSize.PixelBytes);
        for (var row = 0; row < area.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pixels.Slice(offset, rowBytes).CopyTo(destination.Slice(row * rowBytes, rowBytes));
            offset += sourceStride;
        }
    }

    /// <summary>Mirrors an image from left to right.</summary>
    /// <param name="source">The image to mirror.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    /// <returns>The mirrored image.</returns>
    public static RedGreenBlueAlphaImage FlipHorizontal(RedGreenBlueAlphaImage source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Size.Width == 1)
        {
            return source;
        }

        var output = GC.AllocateUninitializedArray<byte>(source.Pixels.Length);
        FlipHorizontal(source.Pixels.Span, source.Size, output, cancellationToken);
        return new(source.Size, output);
    }

    /// <summary>Mirrors packed RGBA pixels from left to right into a caller's buffer, allocating nothing.</summary>
    /// <param name="pixels">The tightly packed source.</param>
    /// <param name="size">The size.</param>
    /// <param name="destination">The output, at least as long as the source and separate from it.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    /// <exception cref="ArgumentOutOfRangeException">A length is wrong, or the buffers overlap.</exception>
    public static void FlipHorizontal(ReadOnlySpan<byte> pixels, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        ImageEditBuffers.Check(pixels, size, destination, size);
        var input = MemoryMarshal.Cast<byte, uint>(pixels);
        var output = MemoryMarshal.Cast<byte, uint>(destination);
        var width = size.Width;
        for (var offset = 0; offset < input.Length; offset += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReverseRow(input.Slice(offset, width), output.Slice(offset, width), Vector128.IsHardwareAccelerated);
        }
    }

    /// <summary>Mirrors an image from top to bottom.</summary>
    /// <param name="source">The image to mirror.</param>
    /// <param name="cancellationToken">Cancels row copying.</param>
    /// <returns>The mirrored image.</returns>
    public static RedGreenBlueAlphaImage FlipVertical(RedGreenBlueAlphaImage source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Size.Height == 1)
        {
            return source;
        }

        var output = GC.AllocateUninitializedArray<byte>(source.Pixels.Length);
        FlipVertical(source.Pixels.Span, source.Size, output, cancellationToken);
        return new(source.Size, output);
    }

    /// <summary>Mirrors packed RGBA pixels from top to bottom into a caller's buffer, allocating nothing.</summary>
    /// <param name="pixels">The tightly packed source.</param>
    /// <param name="size">The size.</param>
    /// <param name="destination">The output, at least as long as the source and separate from it.</param>
    /// <param name="cancellationToken">Cancels row copying.</param>
    /// <exception cref="ArgumentOutOfRangeException">A length is wrong, or the buffers overlap.</exception>
    public static void FlipVertical(ReadOnlySpan<byte> pixels, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        ImageEditBuffers.Check(pixels, size, destination, size);
        var stride = size.Width * ImageSize.PixelBytes;
        for (var offset = 0; offset < pixels.Length; offset += stride)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pixels.Slice(offset, stride).CopyTo(destination.Slice(pixels.Length - offset - stride, stride));
        }
    }

    /// <summary>Rotates an image by a quarter turn clockwise.</summary>
    /// <param name="source">The image to rotate.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    /// <returns>The rotated image, with its width and height swapped.</returns>
    public static RedGreenBlueAlphaImage RotateClockwise(RedGreenBlueAlphaImage source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var output = GC.AllocateUninitializedArray<byte>(source.Pixels.Length);
        RotateClockwise(source.Pixels.Span, source.Size, output, cancellationToken);
        return new(new(Width: source.Size.Height, Height: source.Size.Width), output);
    }

    /// <summary>Rotates packed RGBA pixels a quarter turn clockwise into a caller's buffer, allocating nothing.</summary>
    /// <param name="pixels">The tightly packed source.</param>
    /// <param name="size">The source size; the output's width and height are swapped.</param>
    /// <param name="destination">The output, at least as long as the source and separate from it.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    /// <exception cref="ArgumentOutOfRangeException">A length is wrong, or the buffers overlap.</exception>
    public static void RotateClockwise(ReadOnlySpan<byte> pixels, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        var (width, height) = size;
        ImageEditBuffers.Check(pixels, size, destination, new(Width: height, Height: width));
        var input = MemoryMarshal.Cast<byte, uint>(pixels);
        var output = MemoryMarshal.Cast<byte, uint>(destination);

        // A source row becomes a destination column, so a row at a time writes one pixel to every destination row. Tiles of 64 source
        // rows by 32 source columns keep the 32 destination rows being written, 256 bytes each, in the first-level cache.
        var byRows = pixels.Length <= SmallTurnBytes;
        for (var top = 0; top < height; top += TurnTileRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bottom = Math.Min(top + TurnTileRows, height);
            for (var left = 0; left < width; left += TurnTileColumns)
            {
                var tile = new ImageTurnTile(top, bottom, left, Math.Min(left + TurnTileColumns, width));
                if (byRows)
                {
                    ImageTurnTile.ClockwiseByRows(input, output, size, tile);
                }
                else
                {
                    ImageTurnTile.ClockwiseByColumns(input, output, size, tile);
                }
            }
        }
    }

    /// <summary>Changes image size using the closest source pixel to each output pixel centre.</summary>
    /// <param name="source">The image to resize.</param>
    /// <param name="size">The output dimensions.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    /// <returns>The resized image.</returns>
    public static RedGreenBlueAlphaImage ResizeNearest(RedGreenBlueAlphaImage source, ImageSize size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Size == size)
        {
            return source;
        }

        var output = GC.AllocateUninitializedArray<byte>(size.RedGreenBlueAlphaByteCount);
        ResizeNearest(source.Pixels.Span, source.Size, size, output, cancellationToken);
        return new(size, output);
    }

    /// <summary>Resizes packed RGBA pixels by taking the closest source pixel to each output pixel centre, into a caller's buffer, allocating nothing.</summary>
    /// <param name="pixels">The tightly packed source.</param>
    /// <param name="source">The source size.</param>
    /// <param name="size">The output size.</param>
    /// <param name="destination">The output, at least four bytes per output pixel, separate from the source.</param>
    /// <param name="cancellationToken">Cancels row processing.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size is empty, a length is wrong, or the buffers overlap.</exception>
    public static void ResizeNearest(ReadOnlySpan<byte> pixels, ImageSize source, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        ImageEditBuffers.Check(pixels, source, destination, size);
        NearestImageResize.Resize(pixels, source, size, destination, cancellationToken);
    }

    /// <summary>Resizes an RGBA8 image with alpha-weighted bilinear interpolation of the stored samples.</summary>
    /// <param name="source">The image to resize.</param>
    /// <param name="size">The output dimensions.</param>
    /// <param name="cancellationToken">Cancels resampling.</param>
    /// <returns>The resized image, or the original if the dimensions are unchanged.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The target dimensions do not fit in an RGBA buffer.</exception>
    public static RedGreenBlueAlphaImage ResizeBilinear(RedGreenBlueAlphaImage source, ImageSize size, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Size == size)
        {
            return source;
        }

        var length = BilinearImageResize.ByteCount(size, ImageResampleLayout.RedGreenBlueAlpha8);
        var destination = GC.AllocateUninitializedArray<byte>(length);
        BilinearImageResize.Run(source.Pixels.Span, source.Size, size, ImageResampleLayout.RedGreenBlueAlpha8, destination, cancellationToken);
        return new(size, destination);
    }

    /// <summary>Resamples packed samples at output pixel centres using bilinear interpolation and edge extension.</summary>
    /// <param name="pixels">The tightly packed, top-down source.</param>
    /// <param name="source">The source dimensions.</param>
    /// <param name="size">The target dimensions.</param>
    /// <param name="layout">The sample layout shared by the input and output.</param>
    /// <param name="destination">The caller's output buffer. It may overlap the source only for an unchanged size.</param>
    /// <param name="cancellationToken">Cancels resampling.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout, dimensions, buffer lengths or overlap are invalid.</exception>
    public static void ResizeBilinear(
        ReadOnlySpan<byte> pixels,
        ImageSize source,
        ImageSize size,
        ImageResampleLayout layout,
        Span<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, BilinearImageResize.ByteCount(source, layout), nameof(pixels));
        var length = BilinearImageResize.ByteCount(size, layout);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        BilinearImageResize.Run(pixels, source, size, layout, destination[..length], cancellationToken);
    }

    /// <summary>Gets the dimensions after grouping input pixels into power-of-two squares.</summary>
    /// <param name="size">The input dimensions.</param>
    /// <param name="levels">The base-two exponent of the square's side length.</param>
    /// <param name="layout">The packed pixel layout.</param>
    /// <returns>The reduced dimensions, rounded up at the right and bottom edges.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The size, level or layout is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetAreaReducedSize(ImageSize size, int levels, ImageAreaLayout layout) =>
        ImageAreaPlan.Create(size, levels, layout).Destination;

    /// <summary>Reduces an RGBA8 image with alpha-weighted averages in linear light.</summary>
    /// <param name="source">The image to reduce.</param>
    /// <param name="levels">The base-two exponent of the square's side length.</param>
    /// <param name="cancellationToken">Cancels block processing.</param>
    /// <returns>The reduced image, or the original if its dimensions are unchanged.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The reduction level is invalid.</exception>
    public static RedGreenBlueAlphaImage ReduceArea(RedGreenBlueAlphaImage source, int levels, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var plan = ImageAreaPlan.Create(source.Size, levels, ImageAreaLayout.RedGreenBlueAlpha8);
        if (plan.Destination == source.Size)
        {
            return source;
        }

        var output = GC.AllocateUninitializedArray<byte>(plan.Destination.RedGreenBlueAlphaByteCount);
        ImageAreaReduction.Run(source.Pixels.Span, output, plan, cancellationToken);
        return new(plan.Destination, output);
    }

    /// <summary>Reduces packed pixels by averaging the samples in each complete or partial square.</summary>
    /// <param name="pixels">The tightly packed source in row order.</param>
    /// <param name="size">The input dimensions.</param>
    /// <param name="levels">The base-two exponent of the square's side length.</param>
    /// <param name="layout">The input and output sample layout.</param>
    /// <param name="destination">The buffer for tightly packed output, separate from the input when reducing.</param>
    /// <param name="cancellationToken">Cancels block processing.</param>
    /// <exception cref="ArgumentOutOfRangeException">The geometry, layout or buffer lengths are invalid, or the buffers overlap during reduction.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ReduceArea(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        int levels,
        ImageAreaLayout layout,
        Span<byte> destination,
        CancellationToken cancellationToken) =>
        ImageAreaReduction.Write(pixels, destination, ImageAreaPlan.Create(size, levels, layout), cancellationToken);

    /// <summary>Gets the dimensions after grouping pixels into square boxes of the given side length.</summary>
    /// <param name="size">The input dimensions.</param>
    /// <param name="factor">The side of each complete box, in pixels.</param>
    /// <param name="layout">The packed pixel layout.</param>
    /// <returns>The reduced dimensions, including partial boxes at the edges.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, factor or layout are invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetBoxReducedSize(ImageSize size, int factor, ImageResampleLayout layout) =>
        ImageAreaPlan.CreateBox(size, factor, layout).Destination;

    /// <summary>Averages stored samples in complete or clipped square boxes, weighting straight RGBA by alpha.</summary>
    /// <param name="pixels">The tightly packed input.</param>
    /// <param name="size">The input dimensions.</param>
    /// <param name="factor">The side of each complete box, in pixels. One copies the input.</param>
    /// <param name="layout">The packed pixel layout shared by input and output.</param>
    /// <param name="destination">The output buffer, separate from the input when reducing.</param>
    /// <param name="cancellationToken">Cancels box reduction.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, factor, layout, buffer lengths or overlap are invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ReduceBox(ReadOnlySpan<byte> pixels, ImageSize size, int factor, ImageResampleLayout layout, Span<byte> destination, CancellationToken cancellationToken) =>
        ImageAreaReduction.Write(pixels, destination, ImageAreaPlan.CreateBox(size, factor, layout), cancellationToken);

    /// <summary>Shrinks a packed raster to exact dimensions, averaging whole boxes before bilinear interpolation.</summary>
    /// <param name="pixels">The tightly packed input.</param>
    /// <param name="source">The input dimensions.</param>
    /// <param name="size">The output dimensions, no larger than the source on either axis.</param>
    /// <param name="layout">The packed pixel layout shared by input and output.</param>
    /// <param name="destination">The output buffer, separate from the input when resizing.</param>
    /// <param name="cancellationToken">Cancels reduction and interpolation.</param>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, layout, buffer lengths or overlap are invalid.</exception>
    public static void Downsample(ReadOnlySpan<byte> pixels, ImageSize source, ImageSize size, ImageResampleLayout layout, Span<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, BilinearImageResize.ByteCount(source, layout), nameof(pixels));
        var length = BilinearImageResize.ByteCount(size, layout);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, source.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, source.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        ImageDownsample.Run(pixels, source, size, layout, destination[..length], cancellationToken);
    }

    /// <summary>Copies pixels in reverse order with a scalar tail.</summary>
    /// <param name="source">The source row.</param>
    /// <param name="destination">The separate destination row.</param>
    /// <param name="vectorize">Whether hardware vector processing is available.</param>
    internal static void ReverseRow(ReadOnlySpan<uint> source, Span<uint> destination, bool vectorize)
    {
        var end = source.Length;
        if (vectorize)
        {
            var lanes = Vector128<uint>.Count;
            for (; end >= lanes; destination = destination[lanes..])
            {
                end -= lanes;
                var pixels = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)end);
                VectorReverse.Pixels(pixels).StoreUnsafe(ref MemoryMarshal.GetReference(destination));
            }
        }

        for (var index = 0; index < end; index++)
        {
            destination[index] = source[end - 1 - index];
        }
    }
}
