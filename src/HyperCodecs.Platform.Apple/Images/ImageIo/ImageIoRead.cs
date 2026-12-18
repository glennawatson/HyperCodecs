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

    /// <summary>The explanation returned if the native samples cannot be copied without changing them.</summary>
    private const string CannotPreserve = "Apple Image I/O could not preserve the straight-alpha color samples.";

    /// <summary>One bit for each alpha mode that stores no alpha; the lowest is <see cref="ImageIoPixels.NoAlpha"/>.</summary>
    private const uint OpaqueAlphaModes = 1U | (1U << (int)ImageIoPixels.SkipLast) | (1U << (int)ImageIoPixels.SkipFirst);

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
            if (!ImageIoProperties.TryGetSize(imageSource.Handle, out size))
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
            if (!ImageIoProperties.TryGetSize(imageSource.Handle, out var dimensions))
            {
                return false;
            }

            reason = WritePixels(imageSource.Handle, dimensions, destination, cancellationToken);
            if (reason is not null)
            {
                return false;
            }

            size = dimensions;
            return true;
        }
    }

    /// <summary>Checks whether the image and its compressed frame are complete and agree on size.</summary>
    /// <param name="source">The native image source.</param>
    /// <param name="image">The decoded image, or zero, which has no size.</param>
    /// <param name="expected">The size found in the metadata.</param>
    /// <returns>Whether the decoded frame is ready to copy.</returns>
    internal static bool IsComplete(nint source, nint image, ImageSize expected) =>
        new ImageIoFrame(
            NativeMethods.CoreGraphicsImageSourceGetStatusAtIndex(source, 0),
            NativeMethods.CoreGraphicsImageGetWidth(image),
            NativeMethods.CoreGraphicsImageGetHeight(image))
        == new ImageIoFrame(CompleteFrame, (ulong)expected.Width, (ulong)expected.Height);

    /// <summary>Identifies native bytes that can be copied without unpremultiplication or swizzling.</summary>
    /// <param name="flags">The CGBitmapInfo flags.</param>
    /// <param name="bitsPerComponent">The bits of one component.</param>
    /// <param name="bitsPerPixel">The bits of one pixel.</param>
    /// <param name="colorModel">The model of the color space.</param>
    /// <returns>Whether the samples are straight RGBA8.</returns>
    internal static bool IsStraightRedGreenBlueAlpha(uint flags, nuint bitsPerComponent, nuint bitsPerPixel, int colorModel)
    {
        // Eight bit components in the default order and in 32 bit big-endian order are the same bytes.
        const uint Mask = (ImageIoPixels.AlphaMask | ImageIoPixels.ByteOrderMask | ImageIoPixels.FloatComponents) & ~ImageIoPixels.ByteOrderBig;
        return new ImageIoLayout(flags & Mask, bitsPerComponent, bitsPerPixel, colorModel)
            == new ImageIoLayout(ImageIoPixels.StraightLast, ImageIoPixels.ComponentBits, ImageIoPixels.BitsPerPixel, ImageIoPixels.RedGreenBlueModel);
    }

    /// <summary>Gets the bytes a Core Foundation data object holds.</summary>
    /// <param name="data">The data object, or zero.</param>
    /// <returns>The bytes, valid while the object is retained; empty for zero.</returns>
    internal static ReadOnlySpan<byte> DataBytes(nint data) =>
        data == 0
            ? default
            : new(NativeMethods.CoreFoundationDataGetBytePointer(data), (int)NativeMethods.CoreFoundationDataGetLength(data));

    /// <summary>Copies bitmap rows into packed rows, leaving any padding behind.</summary>
    /// <param name="data">The native rows.</param>
    /// <param name="stride">The bytes from one native row to the next.</param>
    /// <param name="size">The packed output dimensions.</param>
    /// <param name="destination">The exact packed output span.</param>
    /// <param name="cancellationToken">Cancels between row copies.</param>
    /// <returns>Whether the data holds every row.</returns>
    internal static bool TryCopyRows(ReadOnlySpan<byte> data, nuint stride, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        var rowBytes = size.Width * ImageIoPixels.BytesPerPixel;
        if (stride < (nuint)rowBytes || stride > int.MaxValue || data.Length < ((long)stride * (size.Height - 1)) + rowBytes)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if ((int)stride == rowBytes)
        {
            data[..destination.Length].CopyTo(destination);
            return true;
        }

        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            data.Slice(row * (int)stride, rowBytes).CopyTo(destination.Slice(row * rowBytes, rowBytes));
        }

        return true;
    }

    /// <summary>Uses a Quartz bitmap context to render an opaque source directly to the caller's RGBA buffer.</summary>
    /// <param name="image">The opaque Core Graphics image.</param>
    /// <param name="size">The stored pixel dimensions.</param>
    /// <param name="space">The output color space.</param>
    /// <param name="destination">The writable RGBA rows.</param>
    /// <returns>Why nothing was rendered, or <see langword="null"/>.</returns>
    internal static string? RenderOpaque(nint image, ImageSize size, nint space, Span<byte> destination)
    {
        fixed (byte* output = destination)
        {
            const uint RedGreenBlueAlpha = ImageIoPixels.ByteOrderBig | ImageIoPixels.PremultipliedLast;
            using var context = new ImageIoObject(NativeMethods.CoreGraphicsBitmapContextCreate(
                output,
                (nuint)size.Width,
                (nuint)size.Height,
                ImageIoPixels.ComponentBits,
                (nuint)size.Width * ImageIoPixels.BytesPerPixel,
                space,
                RedGreenBlueAlpha));
            if (context.Handle == 0)
            {
                return "Apple Core Graphics could not create the destination bitmap.";
            }

            NativeMethods.CoreGraphicsContextSetBlendMode(context.Handle, BlendCopy);
            NativeMethods.CoreGraphicsContextDrawImage(context.Handle, new(0, 0, size.Width, size.Height), image);
            return null;
        }
    }

    /// <summary>Validates the decoded dimensions and selects a pixel path compatible with straight RGBA8.</summary>
    /// <param name="source">The native image source.</param>
    /// <param name="size">The metadata dimensions checked against the decoded image.</param>
    /// <param name="destination">The caller's pixel buffer.</param>
    /// <param name="cancellationToken">Cancels between decoding and rendering.</param>
    /// <returns>Why no complete frame was written, or <see langword="null"/>.</returns>
    internal static string? WritePixels(nint source, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        var length = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        cancellationToken.ThrowIfCancellationRequested();
        using var image = new ImageIoObject(NativeMethods.CoreGraphicsImageSourceCreateImageAtIndex(source, 0, 0));
        if (!IsComplete(source, image.Handle, size))
        {
            return InvalidSource;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var flags = NativeMethods.CoreGraphicsImageGetBitmapInfo(image.Handle);
        var output = destination[..length];
        if ((OpaqueAlphaModes & (1U << (int)(flags & ImageIoPixels.AlphaMask))) != 0)
        {
            using var space = ImageIoPixels.CreateSrgb();
            var failure = RenderOpaque(image.Handle, size, space.Handle, output);
            cancellationToken.ThrowIfCancellationRequested();
            return failure;
        }

        if (!IsStraightRedGreenBlueAlpha(
            flags,
            NativeMethods.CoreGraphicsImageGetBitsPerComponent(image.Handle),
            NativeMethods.CoreGraphicsImageGetBitsPerPixel(image.Handle),
            NativeMethods.CoreGraphicsColorSpaceGetModel(NativeMethods.CoreGraphicsImageGetColorSpace(image.Handle))))
        {
            return CannotPreserve;
        }

        using var data = new ImageIoObject(NativeMethods.CoreGraphicsDataProviderCopyData(NativeMethods.CoreGraphicsImageGetDataProvider(image.Handle)));
        var stride = NativeMethods.CoreGraphicsImageGetBytesPerRow(image.Handle);
        return TryCopyRows(DataBytes(data.Handle), stride, size, output, cancellationToken) ? null : CannotPreserve;
    }

    /// <summary>Opens an encoded image from a provider held by the caller.</summary>
    /// <param name="provider">The provider wrapping the pinned input.</param>
    /// <returns>An owned source, or zero if no image format matched.</returns>
    private static ImageIoObject Open(ImageIoObject provider) =>
        new(NativeMethods.CoreGraphicsImageSourceCreateWithDataProvider(provider.Handle, 0));
}
