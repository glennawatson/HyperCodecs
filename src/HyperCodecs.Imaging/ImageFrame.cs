// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// An image held as premultiplied four-byte pixels, red, green, blue then alpha, with rows packed one after another. The pixels come
/// from a shared pool, so dispose the frame, usually with <see langword="using"/>, to return them.
/// </summary>
/// <remarks>
/// Rows are packed with no padding and the pool's arrays are not aligned to cache lines. <c>ImageAlignmentBenchmarks</c> found no gain
/// for the vector loops from starting a frame on a 64-byte boundary, so frames use no extra memory for alignment.
/// </remarks>
[DebuggerDisplay("ImageFrame {Size}")]
public sealed class ImageFrame : IDisposable
{
    /// <summary>The rented pixel array, which may be longer than the frame, or <see langword="null"/> once disposed.</summary>
    private byte[]? _pixels;

    /// <summary>Initializes a new instance of the <see cref="ImageFrame"/> class with a rented array.</summary>
    /// <param name="size">The checked dimensions.</param>
    /// <param name="pixels">The rented array, at least as long as the frame.</param>
    private ImageFrame(ImageSize size, byte[] pixels)
    {
        Size = size;
        _pixels = pixels;
    }

    /// <summary>Gets the dimensions in pixels.</summary>
    public ImageSize Size { get; }

    /// <summary>Gets the layout of <see cref="Pixels"/>: packed rows of four-byte pixels.</summary>
    public ImageBufferLayout Layout => ImageBufferLayout.Packed(Size);

    /// <summary>Gets the premultiplied pixels.</summary>
    /// <exception cref="ObjectDisposedException">The frame was disposed.</exception>
    public Span<byte> Pixels
    {
        get
        {
            var pixels = Volatile.Read(ref _pixels);
            ObjectDisposedException.ThrowIf(pixels is null, this);
            return pixels.AsSpan(0, Size.Width * Size.Height * FramePixel.Bytes);
        }
    }

    /// <summary>Creates a frame whose pixels are all clear.</summary>
    /// <param name="size">The dimensions in pixels.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive or the frame is too large for one buffer.</exception>
    public static ImageFrame Create(ImageSize size)
    {
        var frame = CreateUninitialized(size);
        frame.Pixels.Clear();
        return frame;
    }

    /// <summary>
    /// Decodes an encoded image straight into a new frame. The decoder writes into the frame's own pooled pixels, which are then
    /// premultiplied in place, so no other image-sized buffer is made.
    /// </summary>
    /// <param name="source">The encoded image, in any format <see cref="ImageDecoders"/> reads.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The frame, which the caller disposes.</returns>
    /// <exception cref="NotSupportedException">The format is not supported.</exception>
    public static ImageFrame Decode(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        var frame = CreateUninitialized(ImageDecoders.GetSize(source.Span, cancellationToken));
        try
        {
            var pixels = frame.Pixels;
            _ = ImageDecoders.Decode(source, pixels, cancellationToken);
            PremultipliedAlpha.Premultiply(pixels, pixels);
            return frame;
        }
        catch
        {
            frame.Dispose();
            throw;
        }
    }

    /// <summary>Creates a frame from straight RGBA pixels, multiplying each colour by its alpha.</summary>
    /// <param name="image">The straight image.</param>
    /// <param name="cancellationToken">Cancels before the conversion.</param>
    /// <returns>The frame.</returns>
    public static ImageFrame FromStraight(RedGreenBlueAlphaImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        return FromStraight(image.Pixels.Span, image.Size, cancellationToken);
    }

    /// <summary>Creates a frame from packed straight RGBA pixels, multiplying each colour by its alpha.</summary>
    /// <param name="pixels">The straight pixels.</param>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="cancellationToken">Cancels before the conversion.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The pixel buffer does not match the dimensions.</exception>
    public static ImageFrame FromStraight(ReadOnlySpan<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var frame = CreateUninitialized(size);
        try
        {
            frame.CopyFromStraight(pixels, cancellationToken);
            return frame;
        }
        catch
        {
            frame.Dispose();
            throw;
        }
    }

    /// <summary>Replaces the pixels with packed straight RGBA pixels of the same size, multiplying each colour by its alpha.</summary>
    /// <param name="pixels">The straight pixels, exactly as long as <see cref="Pixels"/>.</param>
    /// <param name="cancellationToken">Cancels before the conversion.</param>
    /// <exception cref="ArgumentOutOfRangeException">The pixel buffer length differs from the frame's.</exception>
    public void CopyFromStraight(ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var destination = Pixels;
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, destination.Length, nameof(pixels));
        PremultipliedAlpha.Premultiply(pixels, destination);
    }

    /// <summary>Writes the pixels as straight RGBA, dividing each colour by its alpha.</summary>
    /// <param name="destination">The packed straight pixels, exactly as long as <see cref="Pixels"/>.</param>
    /// <param name="cancellationToken">Cancels before the conversion.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination length differs from the frame's.</exception>
    public void CopyStraightTo(Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var pixels = Pixels;
        ArgumentOutOfRangeException.ThrowIfNotEqual(destination.Length, pixels.Length, nameof(destination));
        PremultipliedAlpha.Unpremultiply(pixels, destination);
    }

    /// <summary>Copies the pixels into a new straight RGBA image, for the encoders.</summary>
    /// <param name="cancellationToken">Cancels before the conversion.</param>
    /// <returns>The image.</returns>
    public RedGreenBlueAlphaImage ToStraight(CancellationToken cancellationToken)
    {
        var pixels = Pixels;
        var buffer = ArrayPool<byte>.Shared.Rent(pixels.Length);
        try
        {
            var straight = buffer.AsSpan(0, pixels.Length);
            CopyStraightTo(straight, cancellationToken);
            return RedGreenBlueAlphaImage.CopyFrom(Size, straight, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Views a rectangle of the frame in place, so an operation on that area copies nothing.</summary>
    /// <param name="area">The rectangle, which is clipped to the frame.</param>
    /// <returns>The view, empty when the rectangle misses the frame. It is valid until the frame is disposed.</returns>
    /// <exception cref="ObjectDisposedException">The frame was disposed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ImageFrameArea GetArea(ImageRectangle area) => ImageFrameArea.Of(Pixels, Layout, area);

    /// <summary>Copies a rectangle of the frame into a new frame.</summary>
    /// <param name="area">The rectangle, which is clipped to the frame.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The new frame, which the caller disposes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The rectangle misses the frame.</exception>
    /// <exception cref="ObjectDisposedException">The frame was disposed.</exception>
    public ImageFrame Crop(ImageRectangle area, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var view = GetArea(area);
        if (view.Pixels.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(area), "The rectangle does not overlap the frame.");
        }

        var result = CreateUninitialized(view.Size);
        var rowBytes = view.Size.Width * FramePixel.Bytes;
        var target = result.Pixels;
        for (var row = 0; row < view.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            view.GetRow(row).CopyTo(target.Slice(row * rowBytes, rowBytes));
        }

        return result;
    }

    /// <summary>Returns the pixels to the shared pool. Later uses of the frame throw.</summary>
    public void Dispose()
    {
        var pixels = Interlocked.Exchange(ref _pixels, null);
        if (pixels is not null)
        {
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    /// <summary>Rents a frame whose pixels hold whatever the pool returned.</summary>
    /// <param name="size">The dimensions.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive or the frame is too large for one buffer.</exception>
    internal static ImageFrame CreateUninitialized(ImageSize size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, int.MaxValue / FramePixel.Bytes / size.Height, nameof(size));
        return new(size, ArrayPool<byte>.Shared.Rent(size.Width * size.Height * FramePixel.Bytes));
    }
}
