// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Netpbm;

/// <summary>Writes raw Netpbm images from packed RGBA8 pixels.</summary>
internal static class NetpbmEncoder
{
    /// <summary>The largest buffer request for a chunk of RGBA pixels.</summary>
    private const int RasterChunkBytes = 16 * 1024;

    /// <summary>Room for the largest PAM header, including two decimal Int32 dimensions.</summary>
    private const int HeaderCapacity = 96;

    /// <summary>The bytes of the P, digit and newline that start a classic header.</summary>
    private const int ClassicPrefixBytes = 3;

    /// <summary>The RGB bytes in each output pixel.</summary>
    private const int RedGreenBlueBytes = PackedRedGreenBlueSamples.PixelBytes;

    /// <summary>Writes a P7 RGB_ALPHA PAM image, preserving all four samples per pixel.</summary>
    /// <param name="pixels">Packed, top-down, straight RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="cancellationToken">Cancels raster writing.</param>
    internal static void EncodePam(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WriteHeader(size, destination, '7');
        pixels = pixels[..size.RedGreenBlueAlphaByteCount];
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
        pixels = pixels[..size.RedGreenBlueAlphaByteCount];
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, RasterChunkBytes);
            var redGreenBlueLength = (length / PixelSizes.RgbaBytes) * RedGreenBlueBytes;
            PackedRedGreenBlueSamples.Copy(pixels[..length], destination.GetSpan(redGreenBlueLength)[..redGreenBlueLength], blueGreenRed: false, Vector128.IsHardwareAccelerated);
            destination.Advance(redGreenBlueLength);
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
        var stride = size.Width * PixelSizes.RgbaBytes;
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
        pixels = pixels[..size.RedGreenBlueAlphaByteCount];
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, RasterChunkBytes);
            var grayLength = length / PixelSizes.RgbaBytes;
            NetpbmGrayRaster.WriteGray(pixels[..length], destination.GetSpan(grayLength)[..grayLength], vectorize: true);
            destination.Advance(grayLength);
            pixels = pixels[length..];
        }
    }

    /// <summary>Writes a single invariant ASCII header before the raster bytes.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="magicDigit">The ASCII digit identifying the Netpbm format.</param>
    internal static void WriteHeader(ImageSize size, IBufferWriter<byte> destination, char magicDigit)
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
        var length = 0;
        if (magicDigit == '7')
        {
            Append(header, ref length, "P7\nWIDTH "u8);
            AppendNumber(header, ref length, size.Width);
            Append(header, ref length, "\nHEIGHT "u8);
            AppendNumber(header, ref length, size.Height);
            Append(header, ref length, "\nDEPTH 4\nMAXVAL 255\nTUPLTYPE RGB_ALPHA\nENDHDR\n"u8);
        }
        else
        {
            header[0] = (byte)'P';
            header[1] = (byte)magicDigit;
            length = ClassicPrefixBytes;
            header[ClassicPrefixBytes - 1] = (byte)'\n';
            AppendNumber(header, ref length, size.Width);
            Append(header, ref length, " "u8);
            AppendNumber(header, ref length, size.Height);
            Append(header, ref length, magicDigit is '1' or '4' ? "\n"u8 : "\n255\n"u8);
        }

        destination.Advance(length);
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
            var packedLength = ((length / PixelSizes.RgbaBytes) + BitsPerByte - 1) / BitsPerByte;
            NetpbmGrayRaster.WriteBitmap(pixels[..length], destination.GetSpan(packedLength)[..packedLength], vectorize: true);
            destination.Advance(packedLength);
            pixels = pixels[length..];
        }
    }

    /// <summary>Copies literal header text after the bytes already written.</summary>
    /// <param name="header">The header buffer.</param>
    /// <param name="length">The bytes written so far, advanced by the text.</param>
    /// <param name="text">The text to append.</param>
    private static void Append(Span<byte> header, ref int length, ReadOnlySpan<byte> text)
    {
        text.CopyTo(header[length..]);
        length += text.Length;
    }

    /// <summary>Writes a decimal dimension after the bytes already written.</summary>
    /// <param name="header">The header buffer.</param>
    /// <param name="length">The bytes written so far, advanced by the digits.</param>
    /// <param name="value">The dimension.</param>
    private static void AppendNumber(Span<byte> header, ref int length, int value)
    {
        // HeaderCapacity holds the longest header, which has two ten-digit dimensions, so the digits always fit.
        _ = value.TryFormat(header[length..], out var written, default, CultureInfo.InvariantCulture);
        length += written;
    }
}
