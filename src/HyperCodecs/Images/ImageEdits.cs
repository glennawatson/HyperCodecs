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
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, source.Size.Width - x, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, source.Size.Height - y, nameof(size));
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Size == size)
        {
            return source;
        }

        var output = GC.AllocateUninitializedArray<byte>(size.RedGreenBlueAlphaByteCount);
        var input = source.Pixels.Span;
        var sourceStride = source.Size.Width * ImageSize.PixelBytes;
        var rowBytes = size.Width * ImageSize.PixelBytes;
        var offset = (y * sourceStride) + (x * ImageSize.PixelBytes);
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            input.Slice(offset, rowBytes).CopyTo(output.AsSpan(row * rowBytes, rowBytes));
            offset += sourceStride;
        }

        return new(size, output);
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
        var input = MemoryMarshal.Cast<byte, uint>(source.Pixels.Span);
        var destination = MemoryMarshal.Cast<byte, uint>(output.AsSpan());
        var width = source.Size.Width;
        for (var offset = 0; offset < input.Length; offset += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReverseRow(input.Slice(offset, width), destination.Slice(offset, width), Vector128.IsHardwareAccelerated);
        }

        return new(source.Size, output);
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
        var input = source.Pixels.Span;
        var stride = source.Size.Width * ImageSize.PixelBytes;
        for (var offset = 0; offset < input.Length; offset += stride)
        {
            cancellationToken.ThrowIfCancellationRequested();
            input.Slice(offset, stride).CopyTo(output.AsSpan(input.Length - offset - stride, stride));
        }

        return new(source.Size, output);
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
        var input = MemoryMarshal.Cast<byte, uint>(source.Pixels.Span);
        var destination = MemoryMarshal.Cast<byte, uint>(output.AsSpan());
        var (width, height) = source.Size;
        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = input.Slice(y * width, width);
            var first = height - 1 - y;
            for (var x = 0; x < row.Length; x++)
            {
                destination[first + (x * height)] = row[x];
            }
        }

        return new(new(Width: height, Height: width), output);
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
        return source.Size == size ? source : NearestImageResize.Resize(source, size, cancellationToken);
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
