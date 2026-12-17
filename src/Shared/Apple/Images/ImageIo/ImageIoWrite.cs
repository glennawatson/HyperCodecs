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

    /// <summary>The full range of the alpha byte in a little-endian pixel word.</summary>
    private const uint AlphaLittleEndian = 0xFF000000;

    /// <summary>The full range of the alpha byte in a big-endian pixel word.</summary>
    private const uint AlphaBigEndian = 0x000000FF;

    /// <summary>How many pixels the opacity scan visits between cancellation checks.</summary>
    private const int OpacityBlock = 4_096;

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
            var written = image.Handle != 0 && TryWriteImage(image.Handle, type, destination, cancellationToken);
            reason = written ? null : "Apple Image I/O could not encode this raster.";
            return written;
        }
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
        if (provider.Handle == 0)
        {
            return default;
        }

        using var colorSpace = ImageIoPixels.CreateSrgb();
        return colorSpace.Handle == 0
            ? default
            : new(NativeMethods.CoreGraphicsImageCreate(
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

    /// <summary>Writes the native image to a Core Foundation data object and commits the completed file.</summary>
    /// <param name="image">The native RGB image.</param>
    /// <param name="type">The UTF-8 image file identifier.</param>
    /// <param name="destination">The caller's destination.</param>
    /// <param name="cancellationToken">Cancels before writing the completed file.</param>
    /// <returns>Whether Image I/O produced a complete file.</returns>
    private static bool TryWriteImage(nint image, ReadOnlySpan<byte> type, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var data = new ImageIoObject(NativeMethods.CoreFoundationDataCreateMutable(0, 0));
        using var identifier = CreateIdentifier(type);
        if (data.Handle == 0 || identifier.Handle == 0)
        {
            return false;
        }

        using var encoder = new ImageIoObject(NativeMethods.CoreGraphicsImageDestinationCreateWithData(data.Handle, identifier.Handle, 1, 0));
        if (encoder.Handle == 0)
        {
            return false;
        }

        NativeMethods.CoreGraphicsImageDestinationAddImage(encoder.Handle, image, 0);
        return NativeMethods.CoreGraphicsImageDestinationFinalize(encoder.Handle) != 0 && TryCommitFile(data.Handle, destination, cancellationToken);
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

    /// <summary>Copies completed native data and advances the writer once.</summary>
    /// <param name="data">The finalized native data object.</param>
    /// <param name="destination">The caller's destination.</param>
    /// <param name="cancellationToken">Cancels before requesting writable storage.</param>
    /// <returns>Whether the file length fits in one span.</returns>
    private static bool TryCommitFile(nint data, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var count = NativeMethods.CoreFoundationDataGetLength(data);
        var bytes = NativeMethods.CoreFoundationDataGetBytePointer(data);
        if (count <= 0 || count > int.MaxValue || bytes is null)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        ReadOnlySpan<byte> encoded = new(bytes, (int)count);
        destination.Write(encoded);
        return true;
    }

    /// <summary>Finds transparency without allocating a channel plane or visiting the RGB bytes individually.</summary>
    /// <param name="pixels">The packed RGBA8 source.</param>
    /// <param name="cancellationToken">Cancels between opacity scan blocks.</param>
    /// <returns>Whether all pixels have maximum channel alpha.</returns>
    private static bool IsOpaque(ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        var words = MemoryMarshal.Cast<byte, uint>(pixels);
        var alpha = BitConverter.IsLittleEndian ? AlphaLittleEndian : AlphaBigEndian;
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
