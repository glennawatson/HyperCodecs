// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Writes eight-bit sequential or progressive JPEG images.</summary>
public static class JpegEncoder
{
    /// <summary>The largest number of rows or columns representable in a JPEG frame header.</summary>
    private const int MaximumDimension = ushort.MaxValue;

    /// <summary>Encodes top-down RGBA8 or RGBX8 at quality 90 without chroma subsampling.</summary>
    /// <param name="pixels">Packed red, green, blue and unused fourth bytes, without row padding.</param>
    /// <param name="size">The image dimensions, which must fit in JPEG's 16-bit dimension fields.</param>
    /// <param name="destination">The output writer into which the JPEG is appended.</param>
    /// <param name="cancellationToken">Cancels before the header or between block rows; output may be incomplete on cancellation.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, JpegEncoderTables.DefaultQuality, JpegChromaSubsampling.Yuv444, destination, cancellationToken);

    /// <summary>Encodes top-down RGBA8 or RGBX8 with the requested quality and chroma sampling.</summary>
    /// <param name="pixels">Packed red, green, blue and unused fourth bytes, without row padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="quality">The quality from 1 to 100, inclusive.</param>
    /// <param name="subsampling">The chroma resolution relative to luminance.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, int quality, JpegChromaSubsampling subsampling, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, new JpegEncodingOptions(quality, 0), subsampling, destination, cancellationToken);

    /// <summary>Encodes top-down RGBA8 or RGBX8 with the requested quality, restart interval and chroma sampling.</summary>
    /// <param name="pixels">Packed red, green, blue and unused fourth bytes, without row padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="subsampling">The chroma resolution relative to luminance.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        JpegEncodingOptions options,
        JpegChromaSubsampling subsampling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        EncodeColour(pixels, size, options, subsampling, JpegEncoderLayout.RedGreenBlueUnused32, destination, cancellationToken);

    /// <summary>Encodes top-down RGB24 with the requested quality and chroma sampling.</summary>
    /// <param name="pixels">Packed red, green and blue bytes, without row padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="quality">The quality from 1 to 100, inclusive.</param>
    /// <param name="subsampling">The chroma resolution relative to luminance.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRedGreenBlue24(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        int quality,
        JpegChromaSubsampling subsampling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        EncodeRedGreenBlue24(pixels, size, new JpegEncodingOptions(quality, 0), subsampling, destination, cancellationToken);

    /// <summary>Encodes top-down RGB24 with the requested quality, restart interval and chroma sampling.</summary>
    /// <param name="pixels">Packed red, green and blue bytes, without row padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="subsampling">The chroma resolution relative to luminance.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeRedGreenBlue24(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        JpegEncodingOptions options,
        JpegChromaSubsampling subsampling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        EncodeColour(pixels, size, options, subsampling, JpegEncoderLayout.RedGreenBlue24, destination, cancellationToken);

    /// <summary>Composites top-down straight BGRA32 over white and encodes the result as baseline JPEG.</summary>
    /// <param name="pixels">Packed blue, green, red and straight alpha bytes, without row padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="quality">The quality from 1 to 100, inclusive.</param>
    /// <param name="subsampling">The chroma resolution relative to luminance.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeBlueGreenRedAlpha32(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        int quality,
        JpegChromaSubsampling subsampling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        EncodeBlueGreenRedAlpha32(pixels, size, new JpegEncodingOptions(quality, 0), subsampling, destination, cancellationToken);

    /// <summary>Composites straight BGRA32 over white and encodes it with the requested restart interval.</summary>
    /// <param name="pixels">Packed top-down blue, green, red and straight alpha bytes, without row padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="subsampling">The chroma resolution relative to luminance.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeBlueGreenRedAlpha32(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        JpegEncodingOptions options,
        JpegChromaSubsampling subsampling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        EncodeColour(pixels, size, options, subsampling, JpegEncoderLayout.BlueGreenRedAlpha32, destination, cancellationToken);

    /// <summary>Encodes packed CMYK as a standalone Adobe JPEG with four full-resolution components.</summary>
    /// <param name="pixels">Top-down cyan, magenta, yellow and black bytes. Zero means no ink and 255 means full ink.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="quality">The quality from 1 to 100, inclusive.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeCyanMagentaYellowBlack32(ReadOnlySpan<byte> pixels, ImageSize size, int quality, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeCyanMagentaYellowBlack32(pixels, size, new JpegEncodingOptions(quality, 0), destination, cancellationToken);

    /// <summary>Encodes packed inks as standalone Adobe CMYK with the requested restart interval.</summary>
    /// <param name="pixels">Top-down cyan, magenta, yellow and black bytes. Zero means no ink and 255 means full ink.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeCyanMagentaYellowBlack32(ReadOnlySpan<byte> pixels, ImageSize size, JpegEncodingOptions options, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeInk(pixels, size, options, JpegColor.AdobeCyanMagentaYellowBlack, JpegChromaSubsampling.Yuv444, destination, cancellationToken);

    /// <summary>Encodes packed CMYK as Adobe YCCK, keeping the black component at full resolution.</summary>
    /// <param name="pixels">Top-down cyan, magenta, yellow and black bytes. Zero means no ink and 255 means full ink.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="quality">The quality from 1 to 100, inclusive.</param>
    /// <param name="subsampling">The resolution of Cb and Cr relative to luma and black.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeLumaChromaBlack(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        int quality,
        JpegChromaSubsampling subsampling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        EncodeLumaChromaBlack(pixels, size, new JpegEncodingOptions(quality, 0), subsampling, destination, cancellationToken);

    /// <summary>Encodes packed CMYK as Adobe YCCK with the requested restart interval and full-resolution black.</summary>
    /// <param name="pixels">Top-down cyan, magenta, yellow and black bytes. Zero means no ink and 255 means full ink.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="subsampling">The resolution of Cb and Cr relative to luma and black.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeLumaChromaBlack(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        JpegEncodingOptions options,
        JpegChromaSubsampling subsampling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        EncodeInk(pixels, size, options, JpegColor.LumaChromaBlack, subsampling, destination, cancellationToken);

    /// <summary>Encodes top-down Gray8 as a single-component JPEG.</summary>
    /// <param name="pixels">One grayscale byte per pixel, without row padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="quality">The quality from 1 to 100, inclusive.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeGray(ReadOnlySpan<byte> pixels, ImageSize size, int quality, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        EncodeGray(pixels, size, new JpegEncodingOptions(quality, 0), destination, cancellationToken);

    /// <summary>Encodes top-down Gray8 as a single-component JPEG with the requested restart interval.</summary>
    /// <param name="pixels">One grayscale byte per pixel, without row padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="destination">The writer to append the JPEG to.</param>
    /// <param name="cancellationToken">Cancels encoding and may leave incomplete output.</param>
    public static void EncodeGray(ReadOnlySpan<byte> pixels, ImageSize size, JpegEncodingOptions options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        Validate(pixels.Length, size, 1, options);
        Write(new(pixels, size, JpegEncoderSampling.Gray, JpegEncoderLayout.Gray), options, destination, cancellationToken);
    }

    /// <summary>Validates packed colour pixels and writes their selected JFIF profile.</summary>
    /// <param name="pixels">The packed colour pixels.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="subsampling">The chroma resolution relative to luminance.</param>
    /// <param name="layout">The packing and alpha treatment of the input.</param>
    /// <param name="destination">The JPEG output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void EncodeColour(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        JpegEncodingOptions options,
        JpegChromaSubsampling subsampling,
        JpegEncoderLayout layout,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        Validate(pixels.Length, size, layout.BytesPerPixel, options);
        var raster = new JpegEncoderRaster(pixels, size, JpegEncoderSampling.ForColour(subsampling), layout);
        Write(raster, options, destination, cancellationToken);
    }

    /// <summary>Validates four packed ink channels and selects their Adobe JPEG representation.</summary>
    /// <param name="pixels">The packed ink values.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="color">The representation to signal in APP14.</param>
    /// <param name="subsampling">The requested chroma resolution for YCCK.</param>
    /// <param name="destination">The JPEG output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void EncodeInk(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        JpegEncodingOptions options,
        JpegColor color,
        JpegChromaSubsampling subsampling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        Validate(pixels.Length, size, JpegEncoderSampling.InkComponents, options);
        var sampling = color == JpegColor.AdobeCyanMagentaYellowBlack
            ? JpegEncoderSampling.CyanMagentaYellowBlack
            : JpegEncoderSampling.ForColour(subsampling) with { Color = color, Components = JpegEncoderSampling.InkComponents };

        // YCCK uses the packed converter on the first three bytes and encodes black separately.
        Write(new(pixels, size, sampling, JpegEncoderLayout.RedGreenBlueUnused32), options, destination, cancellationToken);
    }

    /// <summary>Validates the image and input length before writing any markers.</summary>
    /// <param name="length">The available pixel bytes.</param>
    /// <param name="size">The requested size.</param>
    /// <param name="bytesPerPixel">The number of bytes in one input pixel.</param>
    /// <param name="options">The quality and restart interval.</param>
    private static void Validate(int length, ImageSize size, int bytesPerPixel, JpegEncodingOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, MaximumDimension, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, MaximumDimension, nameof(size));
        var (quality, restartInterval) = options;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quality);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quality, JpegEncoderTables.MaximumQuality);
        ArgumentOutOfRangeException.ThrowIfNegative(restartInterval);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(restartInterval, (int)ushort.MaxValue);
        var refinementBits = options.SuccessiveApproximationBits;
        ArgumentOutOfRangeException.ThrowIfNegative(refinementBits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(refinementBits, options.Progressive ? JpegDiscreteCosineTransformSpectral.ApproximationLimit : 0);
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)length, (long)size.Width * size.Height * bytesPerPixel, "pixels");
    }

    /// <summary>Writes the frame with the quantisation tables for the selected quality.</summary>
    /// <param name="raster">The input pixels, dimensions and sampling factors.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void Write(JpegEncoderRaster raster, JpegEncodingOptions options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var quality = options.Quality;
        if (quality == JpegEncoderTables.DefaultQuality)
        {
            WriteWithTables(raster, JpegEncoderTables.QuantisationSteps, JpegEncoderTables.QuantisationFactors, options, destination, cancellationToken);
            return;
        }

        var count = raster.Sampling.TablePairs * JpegDiscreteCosineTransformOrder.Coefficients;
        Span<byte> steps = stackalloc byte[JpegEncoderTables.QuantisationLength];
        Span<float> factors = stackalloc float[JpegEncoderTables.QuantisationLength];
        JpegEncoderTables.CreateQuantisation(quality, steps[..count], factors[..count]);
        WriteWithTables(raster, steps, factors, options, destination, cancellationToken);
    }

    /// <summary>Writes the complete file using the supplied quantisation tables.</summary>
    /// <param name="raster">The input pixels, dimensions and sampling factors.</param>
    /// <param name="steps">The table entries written to DQT.</param>
    /// <param name="factors">The reciprocal of the table entries.</param>
    /// <param name="options">The entropy options for this scan.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void WriteWithTables(
        JpegEncoderRaster raster,
        ReadOnlySpan<byte> steps,
        ReadOnlySpan<float> factors,
        JpegEncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var restartInterval = (ushort)options.RestartInterval;
        if (options.Progressive)
        {
            JpegProgressiveEncoder.Write(raster, steps, factors, options, destination, cancellationToken);
            return;
        }

        if (options.OptimizeHuffman)
        {
            WriteOptimized(raster, steps, factors, restartInterval, destination, cancellationToken);
            return;
        }

        JpegEncoderMarkers.WriteHeader(raster.Size, raster.Sampling, steps, [], restartInterval, JpegMarker.StartOfFrame0, destination);
        JpegEncoderMarkers.WriteScan(raster.Sampling, JpegEncoderBand.Sequential, 0, raster.Sampling.Components, destination);
        JpegEncoderScan.Write(raster, factors, JpegEncoderTables.HuffmanCodes, restartInterval, destination, cancellationToken);
        JpegEncoderMarkers.WriteEnd(destination);
    }

    /// <summary>Counts symbols before writing the header and uses the resulting image-specific Huffman tables.</summary>
    /// <param name="raster">The input pixels, dimensions and sampling factors.</param>
    /// <param name="steps">The table entries written to DQT.</param>
    /// <param name="factors">The reciprocal of the table entries.</param>
    /// <param name="restartInterval">The number of coded units per restart interval, or zero.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels both passes.</param>
    private static void WriteOptimized(
        JpegEncoderRaster raster,
        ReadOnlySpan<byte> steps,
        ReadOnlySpan<float> factors,
        ushort restartInterval,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        Span<uint> frequencies = stackalloc uint[JpegEncoderTables.HuffmanEntries];
        JpegEncoderScan.Count(raster, factors, restartInterval, frequencies, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        Span<byte> definitions = stackalloc byte[JpegHuffmanOptimizer.MaximumDefinitionBytes];
        Span<uint> codes = stackalloc uint[JpegEncoderTables.HuffmanEntries];
        var length = JpegHuffmanOptimizer.Build(frequencies, raster.Sampling.TablePairs, definitions, codes);
        JpegEncoderMarkers.WriteHeader(raster.Size, raster.Sampling, steps, definitions[..length], restartInterval, JpegMarker.StartOfFrame0, destination);
        JpegEncoderMarkers.WriteScan(raster.Sampling, JpegEncoderBand.Sequential, 0, raster.Sampling.Components, destination);
        JpegEncoderScan.Write(raster, factors, codes, restartInterval, destination, cancellationToken);
        JpegEncoderMarkers.WriteEnd(destination);
    }
}
