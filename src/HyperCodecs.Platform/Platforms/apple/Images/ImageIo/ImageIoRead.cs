// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>Reads the first frame of an Apple Image I/O source.</summary>
internal static unsafe class ImageIoRead
{
    /// <summary>The status of a complete Image I/O frame.</summary>
    private const int CompleteFrame = 0;

    /// <summary>The Core Graphics mode that replaces the destination, regardless of its previous contents.</summary>
    private const int BlendCopy = 17;

    /// <summary>The explanation returned if a file does not provide complete, usable frame dimensions.</summary>
    private const string InvalidSource = "Apple Image I/O could not read a complete raster frame.";

    /// <summary>Reads stored dimensions before asking Image I/O to decode pixels.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="size">Receives the dimensions in pixels.</param>
    /// <param name="reason">Receives why the dimensions could not be read.</param>
    /// <param name="cancellationToken">Cancels before returning the dimensions.</param>
    /// <returns>Whether the source declares supported dimensions.</returns>
    internal static bool TryGetSize(ReadOnlySpan<byte> source, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        size = default;
        reason = InvalidSource;
        if (source.IsEmpty)
        {
            return false;
        }

        fixed (byte* encoded = source)
        {
            using var provider = ImageIoPixels.WrapPinned(encoded, source.Length);
            using var imageSource = Open(provider);
            if (imageSource.Handle == 0 || !ImageIoProperties.TryGetSize(imageSource.Handle, out size))
            {
                return false;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        reason = null;
        return true;
    }

    /// <summary>Reads the first frame into packed straight RGBA8.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="destination">The output buffer, separate from the input.</param>
    /// <param name="size">Receives the dimensions on success.</param>
    /// <param name="reason">Receives why no complete frame could be read.</param>
    /// <param name="cancellationToken">Cancels between native operations and row copies.</param>
    /// <returns>Whether an entire frame was written.</returns>
    internal static bool TryDecode(ReadOnlySpan<byte> source, Span<byte> destination, out ImageSize size, out string? reason, CancellationToken cancellationToken)
    {
        size = default;
        reason = InvalidSource;
        if (source.IsEmpty)
        {
            return false;
        }

        fixed (byte* encoded = source)
        {
            using var provider = ImageIoPixels.WrapPinned(encoded, source.Length);
            using var imageSource = Open(provider);
            if (imageSource.Handle == 0 || !ImageIoProperties.TryGetSize(imageSource.Handle, out var dimensions))
            {
                return false;
            }

            if (!TryWritePixels(imageSource.Handle, dimensions, destination, out reason, cancellationToken))
            {
                return false;
            }

            size = dimensions;
            return true;
        }
    }

    /// <summary>Opens an encoded image from a provider held by the caller.</summary>
    /// <param name="provider">The provider wrapping the pinned input.</param>
    /// <returns>An owned source, or zero if no image format matched.</returns>
    private static ImageIoObject Open(ImageIoObject provider) =>
        provider.Handle == 0 ? default : new(NativeMethods.CoreGraphicsImageSourceCreateWithDataProvider(provider.Handle, 0));

    /// <summary>Validates the decoded dimensions and selects a pixel path compatible with straight RGBA8.</summary>
    /// <param name="source">The native image source.</param>
    /// <param name="size">The metadata dimensions checked against the decoded image.</param>
    /// <param name="destination">The caller's pixel buffer.</param>
    /// <param name="reason">Receives why the native pixels could not be copied.</param>
    /// <param name="cancellationToken">Cancels between decoding and rendering.</param>
    /// <returns>Whether a complete frame fits the pixel contract.</returns>
    private static bool TryWritePixels(nint source, ImageSize size, Span<byte> destination, out string? reason, CancellationToken cancellationToken)
    {
        var length = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        cancellationToken.ThrowIfCancellationRequested();
        using var image = new ImageIoObject(NativeMethods.CoreGraphicsImageSourceCreateImageAtIndex(source, 0, 0));
        if (!IsComplete(source, image.Handle, size))
        {
            reason = InvalidSource;
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var flags = NativeMethods.CoreGraphicsImageGetBitmapInfo(image.Handle);
        var alpha = flags & ImageIoPixels.AlphaMask;
        var output = destination[..length];
        if (alpha is ImageIoPixels.NoAlpha or ImageIoPixels.SkipLast or ImageIoPixels.SkipFirst)
        {
            var rendered = RenderOpaque(image.Handle, size, output);
            cancellationToken.ThrowIfCancellationRequested();
            reason = rendered ? null : "Apple Core Graphics could not create the destination bitmap.";
            return rendered;
        }

        var copied = IsStraightRedGreenBlueAlpha(image.Handle, flags) && CopyStraightRedGreenBlueAlpha(image.Handle, size, output, cancellationToken);
        reason = copied ? null : "Apple Image I/O could not preserve the straight-alpha color samples.";
        return copied;
    }

    /// <summary>Checks whether the image and its compressed frame are complete and agree on size.</summary>
    /// <param name="source">The native image source.</param>
    /// <param name="image">The decoded image, or zero.</param>
    /// <param name="expected">The size found in the metadata.</param>
    /// <returns>Whether the decoded frame is ready to copy.</returns>
    private static bool IsComplete(nint source, nint image, ImageSize expected) =>
        image != 0
        && NativeMethods.CoreGraphicsImageSourceGetStatusAtIndex(source, 0) == CompleteFrame
        && NativeMethods.CoreGraphicsImageGetWidth(image) == (nuint)expected.Width
        && NativeMethods.CoreGraphicsImageGetHeight(image) == (nuint)expected.Height;

    /// <summary>Identifies native bytes that can be copied without unpremultiplication or swizzling.</summary>
    /// <param name="image">The decoded native image.</param>
    /// <param name="flags">The CGBitmapInfo flags.</param>
    /// <returns>Whether the provider stores straight RGBA8.</returns>
    private static bool IsStraightRedGreenBlueAlpha(nint image, uint flags)
    {
        const uint Mask = ImageIoPixels.AlphaMask | ImageIoPixels.ByteOrderMask | ImageIoPixels.FloatComponents;
        const uint StraightRedGreenBlueAlpha = ImageIoPixels.StraightLast | ImageIoPixels.ByteOrderBig;
        var space = NativeMethods.CoreGraphicsImageGetColorSpace(image);
        return (flags & Mask) == StraightRedGreenBlueAlpha
            && NativeMethods.CoreGraphicsImageGetBitsPerComponent(image) == ImageIoPixels.ComponentBits
            && NativeMethods.CoreGraphicsImageGetBitsPerPixel(image) == ImageIoPixels.BitsPerPixel
            && space != 0 && NativeMethods.CoreGraphicsColorSpaceGetModel(space) == ImageIoPixels.RedGreenBlueModel;
    }

    /// <summary>Copies a straight-alpha bitmap without touching padding or hidden RGB.</summary>
    /// <param name="image">The decoded native image with a compatible pixel layout.</param>
    /// <param name="size">The packed output dimensions.</param>
    /// <param name="destination">The exact packed output span.</param>
    /// <param name="cancellationToken">Cancels between row copies.</param>
    /// <returns>Whether the provider furnished all rows.</returns>
    private static bool CopyStraightRedGreenBlueAlpha(nint image, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        var provider = NativeMethods.CoreGraphicsImageGetDataProvider(image);
        if (provider == 0)
        {
            return false;
        }

        var nativeStride = NativeMethods.CoreGraphicsImageGetBytesPerRow(image);
        var rowBytes = size.Width * ImageIoPixels.BytesPerPixel;
        if (nativeStride < (nuint)rowBytes || nativeStride > int.MaxValue)
        {
            return false;
        }

        var stride = (int)nativeStride;
        using var data = new ImageIoObject(NativeMethods.CoreGraphicsDataProviderCopyData(provider));
        if (data.Handle == 0 || NativeMethods.CoreFoundationDataGetLength(data.Handle) < ((long)stride * (size.Height - 1)) + rowBytes)
        {
            return false;
        }

        var bytes = NativeMethods.CoreFoundationDataGetBytePointer(data.Handle);
        if (bytes is null)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (stride == rowBytes)
        {
            new ReadOnlySpan<byte>(bytes, destination.Length).CopyTo(destination);
            return true;
        }

        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            new ReadOnlySpan<byte>(bytes + ((nint)row * stride), rowBytes).CopyTo(destination.Slice(row * rowBytes, rowBytes));
        }

        return true;
    }

    /// <summary>Uses a Quartz bitmap context to render an opaque source directly to the caller's RGBA buffer.</summary>
    /// <param name="image">The opaque Core Graphics image.</param>
    /// <param name="size">The stored pixel dimensions.</param>
    /// <param name="destination">The writable RGBA rows.</param>
    /// <returns>Whether a compatible bitmap context was created and rendered.</returns>
    private static bool RenderOpaque(nint image, ImageSize size, Span<byte> destination)
    {
        using var space = ImageIoPixels.CreateSrgb();
        if (space.Handle == 0)
        {
            return false;
        }

        fixed (byte* output = destination)
        {
            const uint RedGreenBlueAlpha = ImageIoPixels.ByteOrderBig | ImageIoPixels.PremultipliedLast;
            using var context = new ImageIoObject(NativeMethods.CoreGraphicsBitmapContextCreate(
                output,
                (nuint)size.Width,
                (nuint)size.Height,
                ImageIoPixels.ComponentBits,
                (nuint)size.Width * ImageIoPixels.BytesPerPixel,
                space.Handle,
                RedGreenBlueAlpha));
            if (context.Handle == 0)
            {
                return false;
            }

            NativeMethods.CoreGraphicsContextSetBlendMode(context.Handle, BlendCopy);
            NativeMethods.CoreGraphicsContextDrawImage(context.Handle, new(0, 0, size.Width, size.Height), image);
            return true;
        }
    }
}
