// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Runtime.Intrinsics;
using System.Text.Unicode;

namespace HyperCodecs.Images.Netpbm;

/// <summary>Writes raw Netpbm images from packed RGBA8 pixels.</summary>
internal static class NetpbmEncoder
{
    /// <summary>The largest buffer request for a chunk of RGBA pixels.</summary>
    private const int RasterChunkBytes = 16 * 1024;

    /// <summary>Room for the largest PAM header, including two decimal Int32 dimensions.</summary>
    private const int HeaderCapacity = 96;

    /// <summary>The RGB bytes in each output pixel.</summary>
    private const int RgbBytes = PackedRgbSamples.PixelBytes;

    /// <summary>Writes a P7 RGB_ALPHA PAM image, preserving all four samples per pixel.</summary>
    /// <param name="pixels">Packed, top-down, straight RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="cancellationToken">Cancels raster writing.</param>
    internal static void EncodePam(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WriteHeader(size, destination, '7');
        pixels = pixels[..size.RgbaByteCount];
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, RasterChunkBytes);
            pixels[..length].CopyTo(destination.GetSpan(length));
            destination.Advance(length);
            pixels = pixels[length..];
        }
    }

    /// <summary>Writes a P6 PPM image, dropping alpha without changing the RGB samples.</summary>
    /// <param name="pixels">Packed, top-down, straight RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="cancellationToken">Cancels raster writing.</param>
    internal static void EncodePpm(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WriteHeader(size, destination, '6');
        pixels = pixels[..size.RgbaByteCount];
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, RasterChunkBytes);
            var rgbLength = (length / ImageSize.PixelBytes) * RgbBytes;
            PackedRgbSamples.Copy(pixels[..length], destination.GetSpan(rgbLength)[..rgbLength], bgr: false, Vector128.IsHardwareAccelerated);
            destination.Advance(rgbLength);
            pixels = pixels[length..];
        }
    }

    /// <summary>Writes a P4 PBM image, mapping luma below 128 to black and ignoring alpha.</summary>
    /// <param name="pixels">Packed, top-down, straight RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="cancellationToken">Cancels raster writing.</param>
    internal static void EncodePbm(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WriteHeader(size, destination, '4');
        var stride = size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < size.Height; row++)
        {
            WriteBitmapRow(pixels[..stride], destination, cancellationToken);
            pixels = pixels[stride..];
        }
    }

    /// <summary>Writes a P5 PGM image with full-range BT.709 luma derived from the encoded RGB channels, ignoring alpha.</summary>
    /// <param name="pixels">Packed, top-down, straight RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="cancellationToken">Cancels raster writing.</param>
    internal static void EncodePgm(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WriteHeader(size, destination, '5');
        pixels = pixels[..size.RgbaByteCount];
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, RasterChunkBytes);
            var grayLength = length / ImageSize.PixelBytes;
            NetpbmGrayRaster.WriteGray(pixels[..length], destination.GetSpan(grayLength)[..grayLength], vectorize: true);
            destination.Advance(grayLength);
            pixels = pixels[length..];
        }
    }

    /// <summary>Writes a bitmap row in bounded chunks without padding between chunks.</summary>
    /// <param name="pixels">One row of packed RGBA pixels.</param>
    /// <param name="destination">The writer receiving the row.</param>
    /// <param name="cancellationToken">Cancels raster writing.</param>
    private static void WriteBitmapRow(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        const int BitsPerByte = NetpbmGrayRaster.BitsPerByte;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The chunk size is a multiple of eight RGBA pixels, so only the row tail needs padding.
            var length = Math.Min(pixels.Length, RasterChunkBytes);
            var packedLength = ((length / ImageSize.PixelBytes) + BitsPerByte - 1) / BitsPerByte;
            NetpbmGrayRaster.WriteBitmap(pixels[..length], destination.GetSpan(packedLength)[..packedLength], vectorize: true);
            destination.Advance(packedLength);
            pixels = pixels[length..];
        }
    }

    /// <summary>Writes a single invariant ASCII header before the raster bytes.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="magicDigit">The ASCII digit identifying the raw Netpbm format.</param>
    /// <exception cref="InvalidOperationException">The header exceeds its reserved capacity.</exception>
    private static void WriteHeader(ImageSize size, IBufferWriter<byte> destination, char magicDigit)
    {
        // PBM: The Layout. PGM and PPM: The Format, Minimal Subset.
        // https://netpbm.sourceforge.net/doc/pbm.html#layout
        // https://netpbm.sourceforge.net/doc/pgm.html#format
        // https://netpbm.sourceforge.net/doc/pgm.html#minimal
        // https://netpbm.sourceforge.net/doc/ppm.html#minimal
        // PAM: The Layout and Defined Tuple Types (Transparent).
        // https://netpbm.sourceforge.net/doc/pam.html#layout
        // https://netpbm.sourceforge.net/doc/pam.html#tupletype
        var header = destination.GetSpan(HeaderCapacity);
        int length;
        var written = magicDigit switch
        {
            '4' => Utf8.TryWrite(header, CultureInfo.InvariantCulture, $"P4\n{size.Width} {size.Height}\n", out length),
            '5' => Utf8.TryWrite(header, CultureInfo.InvariantCulture, $"P5\n{size.Width} {size.Height}\n255\n", out length),
            '6' => Utf8.TryWrite(header, CultureInfo.InvariantCulture, $"P6\n{size.Width} {size.Height}\n255\n", out length),
            _ => Utf8.TryWrite(header, CultureInfo.InvariantCulture, $"P7\nWIDTH {size.Width}\nHEIGHT {size.Height}\nDEPTH 4\nMAXVAL 255\nTUPLTYPE RGB_ALPHA\nENDHDR\n", out length),
        };
        if (!written)
        {
            throw new InvalidOperationException("The Netpbm header exceeds its reserved capacity.");
        }

        destination.Advance(length);
    }
}
