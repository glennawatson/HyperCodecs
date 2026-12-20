// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Netpbm;

/// <summary>Writes the ASCII PBM, PGM and PPM formats from packed RGBA8 pixels.</summary>
internal static class NetpbmPlainEncoder
{
    /// <summary>Maximum line length in the plain Netpbm formats, excluding the newline.</summary>
    private const int LineLimit = 70;

    /// <summary>The most characters occupied by a byte sample and its separator.</summary>
    private const int SampleWidth = 4;

    /// <summary>Writes a plain PBM bitmap, ignoring alpha.</summary>
    /// <param name="pixels">The top-down RGBA8 pixels.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodePbm(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, '1', sizeof(ushort), cancellationToken);

    /// <summary>Writes a plain PGM image using the same luma as the binary PGM writer.</summary>
    /// <param name="pixels">The top-down RGBA8 pixels.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodePgm(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, '2', SampleWidth, cancellationToken);

    /// <summary>Writes a plain PPM image, ignoring alpha.</summary>
    /// <param name="pixels">The top-down RGBA8 pixels.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodePpm(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, '3', PackedRedGreenBlueSamples.PixelBytes * SampleWidth, cancellationToken);

    /// <summary>Writes one header followed by bounded lines of ASCII samples.</summary>
    /// <param name="pixels">The top-down RGBA8 pixels.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="magicDigit">The format digit.</param>
    /// <param name="pixelWidth">The maximum serialized width of one pixel.</param>
    /// <param name="cancellationToken">Cancels between lines.</param>
    private static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, char magicDigit, int pixelWidth, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        NetpbmEncoder.WriteHeader(size, destination, magicDigit);
        var lineBytes = (LineLimit / pixelWidth) * PixelSizes.RgbaBytes;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, lineBytes);
            var line = destination.GetSpan(LineLimit);
            var written = 0;
            for (var offset = 0; offset < length; offset += PixelSizes.RgbaBytes)
            {
                WritePixel(pixels[offset..], line, ref written, magicDigit);
            }

            line[written - 1] = (byte)'\n';
            destination.Advance(written);
            pixels = pixels[length..];
        }
    }

    /// <summary>Appends the components of a pixel in the requested colour model.</summary>
    /// <param name="pixel">The RGBA input starting at the pixel.</param>
    /// <param name="line">The current ASCII line.</param>
    /// <param name="written">The number of bytes already written.</param>
    /// <param name="magicDigit">The format digit.</param>
    private static void WritePixel(ReadOnlySpan<byte> pixel, Span<byte> line, ref int written, char magicDigit)
    {
        if (magicDigit == '3')
        {
            foreach (var sample in pixel[..PackedRedGreenBlueSamples.PixelBytes])
            {
                AppendSample(sample, line, ref written);
            }

            return;
        }

        var gray = NetpbmGrayRaster.GrayPixel(pixel);
        var component = magicDigit == '2' ? gray : (byte)(gray < NetpbmGrayRaster.WhiteThreshold ? 1 : 0);
        AppendSample(component, line, ref written);
    }

    /// <summary>Appends one decimal sample and a separator.</summary>
    /// <param name="sample">The byte sample.</param>
    /// <param name="line">The current ASCII line.</param>
    /// <param name="written">The number of bytes already written.</param>
    private static void AppendSample(byte sample, Span<byte> line, ref int written)
    {
        _ = sample.TryFormat(line[written..], out var count, default, CultureInfo.InvariantCulture);
        written += count;
        line[written] = (byte)' ';
        written++;
    }
}
