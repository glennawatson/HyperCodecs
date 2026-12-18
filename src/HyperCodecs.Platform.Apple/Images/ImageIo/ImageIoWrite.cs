// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Platform.Images.ImageIo;

/// <summary>Writes opaque lossless images and JPEG through Apple Image I/O.</summary>
internal static unsafe class ImageIoWrite
{
    /// <summary>The Core Foundation UTF-8 encoding identifier.</summary>
    private const uint Utf8Encoding = 0x08000100;

    /// <summary>How many pixels the opacity scan visits between cancellation checks.</summary>
    private const int OpacityBlock = 4_096;

    /// <summary>The explanation returned when Image I/O gives no file.</summary>
    private const string NotEncoded = "Apple Image I/O could not encode this raster.";

    /// <summary>Gets the bytes of a pixel whose only set bits are its alpha.</summary>
    private static ReadOnlySpan<byte> AlphaBytes => [0, 0, 0, byte.MaxValue];

    /// <summary>Encodes the raster completely before touching the caller's buffer writer.</summary>
    /// <param name="format">The output file format.</param>
    /// <param name="pixels">The top-down RGBA8 rows.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The caller's destination.</param>
    /// <param name="reason">Receives why Image I/O did not write a file.</param>
    /// <param name="cancellationToken">Cancels before committing the file.</param>
    /// <returns>Whether a complete file was written.</returns>
    internal static bool TryEncode(ImageFileFormat format, ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, out string? reason, CancellationToken cancellationToken)
    {
        var type = TypeIdentifier(format);
        if (type.IsEmpty)
        {
            reason = "Apple Image I/O does not support this output format.";
            return false;
        }

        // Image I/O may premultiply alpha while encoding. Only JPEG intentionally discards it.
        if (format != ImageFileFormat.Jpeg && !IsOpaque(pixels, cancellationToken))
        {
            reason = "The Apple encoder cannot guarantee preservation of straight-alpha color samples.";
            return false;
        }

        fixed (byte* source = pixels)
        {
            using var provider = ImageIoPixels.WrapPinned(source, pixels.Length);
            using var image = CreateImage(provider, size);
            reason = WriteImage(image.Handle, type, destination, cancellationToken);
            return reason is null;
        }
    }

    /// <summary>Writes a native image to a Core Foundation data object and commits the completed file.</summary>
    /// <param name="image">The native RGB image, or zero.</param>
    /// <param name="type">The UTF-8 image file identifier with its terminator.</param>
    /// <param name="destination">The caller's destination.</param>
    /// <param name="cancellationToken">Cancels before writing the completed file.</param>
    /// <returns>Why no file was written, or <see langword="null"/>.</returns>
    internal static string? WriteImage(nint image, ReadOnlySpan<byte> type, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var data = new ImageIoObject(NativeMethods.CoreFoundationDataCreateMutable(0, 0));
        using var identifier = CreateIdentifier(type);
        using var encoder = new ImageIoObject(NativeMethods.CoreGraphicsImageDestinationCreateWithData(data.Handle, identifier.Handle, 1, 0));
        if (image == 0 || encoder.Handle == 0)
        {
            return NotEncoded;
        }

        NativeMethods.CoreGraphicsImageDestinationAddImage(encoder.Handle, image, 0);

        // Finalize answers 0 or 1, so a file it could not finish counts as no bytes.
        var length = NativeMethods.CoreGraphicsImageDestinationFinalize(encoder.Handle) * NativeMethods.CoreFoundationDataGetLength(data.Handle);
        return TryCommitFile(NativeMethods.CoreFoundationDataGetBytePointer(data.Handle), length, destination, cancellationToken) ? null : NotEncoded;
    }

    /// <summary>Copies completed native data and advances the writer once.</summary>
    /// <param name="bytes">The start of the file.</param>
    /// <param name="count">The bytes in the file.</param>
    /// <param name="destination">The caller's destination.</param>
    /// <param name="cancellationToken">Cancels before requesting writable storage.</param>
    /// <returns>Whether there is a file whose length fits in one span.</returns>
    internal static bool TryCommitFile(byte* bytes, nint count, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        if ((nuint)(count - 1) >= int.MaxValue)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        destination.Write(new(bytes, (int)count));
        return true;
    }

    /// <summary>Maps the output format to its public Apple Uniform Type Identifier.</summary>
    /// <param name="format">The chosen file format.</param>
    /// <returns>A null-terminated UTF-8 identifier, or an empty span.</returns>
    private static ReadOnlySpan<byte> TypeIdentifier(ImageFileFormat format) => format switch
    {
        ImageFileFormat.Bmp => "com.microsoft.bmp\0"u8,
        ImageFileFormat.Jpeg => "public.jpeg\0"u8,
        ImageFileFormat.Png => "public.png\0"u8,
        ImageFileFormat.Tiff => "public.tiff\0"u8,
        _ => [],
    };

    /// <summary>Creates an sRGB image whose input alpha byte is used as padding.</summary>
    /// <param name="provider">The provider over the caller's pinned RGBA8 pixels.</param>
    /// <param name="size">The packed raster dimensions.</param>
    /// <returns>An owned native image, or zero.</returns>
    private static ImageIoObject CreateImage(ImageIoObject provider, ImageSize size)
    {
        using var colorSpace = ImageIoPixels.CreateSrgb();
        return new(NativeMethods.CoreGraphicsImageCreate(
            (nuint)size.Width,
            (nuint)size.Height,
            ImageIoPixels.ComponentBits,
            ImageIoPixels.BitsPerPixel,
            (nuint)size.Width * ImageIoPixels.BytesPerPixel,
            colorSpace.Handle,
            ImageIoPixels.ByteOrderBig | ImageIoPixels.SkipLast,
            provider.Handle,
            0,
            0,
            0));
    }

    /// <summary>Creates the Core Foundation string used to select the encoder.</summary>
    /// <param name="type">The UTF-8 identifier including its terminator.</param>
    /// <returns>An owned string, or zero.</returns>
    private static ImageIoObject CreateIdentifier(ReadOnlySpan<byte> type)
    {
        fixed (byte* characters = type)
        {
            return new(NativeMethods.CoreFoundationStringCreateWithCString(0, characters, Utf8Encoding));
        }
    }

    /// <summary>Finds transparency without allocating a channel plane or visiting the RGB bytes individually.</summary>
    /// <param name="pixels">The packed RGBA8 source.</param>
    /// <param name="cancellationToken">Cancels between opacity scan blocks.</param>
    /// <returns>Whether all pixels have maximum channel alpha.</returns>
    private static bool IsOpaque(ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        var words = MemoryMarshal.Cast<byte, uint>(pixels);
        var alpha = MemoryMarshal.Read<uint>(AlphaBytes);
        var mask = Vector128.Create(alpha);
        while (!words.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(words.Length, OpacityBlock);
            if (!IsOpaqueBlock(words[..count], mask, alpha))
            {
                return false;
            }

            words = words[count..];
        }

        return true;
    }

    /// <summary>Checks the alpha bytes in one bounded group with a scalar tail.</summary>
    /// <param name="words">The native-order packed pixels.</param>
    /// <param name="mask">The vector with the full-alpha bit mask in each lane.</param>
    /// <param name="alpha">The equivalent scalar mask.</param>
    /// <returns>Whether every pixel is opaque.</returns>
    private static bool IsOpaqueBlock(ReadOnlySpan<uint> words, Vector128<uint> mask, uint alpha)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            while (words.Length >= Vector128<uint>.Count)
            {
                var vector = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(words));
                if (!Vector128.EqualsAll(vector & mask, mask))
                {
                    return false;
                }

                words = words[Vector128<uint>.Count..];
            }
        }

        foreach (var word in words)
        {
            if ((word & alpha) != alpha)
            {
                return false;
            }
        }

        return true;
    }
}
