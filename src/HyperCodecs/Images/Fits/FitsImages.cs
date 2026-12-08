// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Images.Fits;

namespace HyperCodecs.Images;

/// <summary>Reads and writes contiguous and losslessly tiled FITS images.</summary>
public static class FitsImages
{
    /// <summary>Reads the dimensions of the first nonempty image in the file.</summary>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="cancellationToken">Cancels header scanning.</param>
    /// <returns>The first plane's width and height.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        GetInformation(source, cancellationToken).Size;

    /// <summary>Reads the stored sample type, calibration, and shape of the first image.</summary>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="cancellationToken">Cancels header scanning.</param>
    /// <returns>The image metadata.</returns>
    /// <exception cref="InvalidDataException">The file is malformed or truncated.</exception>
    /// <exception cref="NotSupportedException">The file has no supported image.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FitsImageInformation GetInformation(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        FitsRasterLayout.Find(source, null, cancellationToken).Information;

    /// <summary>Reads the stored sample type, calibration, and shape of the selected image.</summary>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="selection">The header data unit and plane to inspect.</param>
    /// <param name="cancellationToken">Cancels header scanning.</param>
    /// <returns>The selected image metadata.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FitsImageInformation GetInformation(ReadOnlySpan<byte> source, FitsImageSelection selection, CancellationToken cancellationToken) =>
        FitsRasterLayout.Find(source, selection, cancellationToken).Information;

    /// <summary>Renders the first image plane in storage order as grayscale RGBA8.</summary>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="redGreenBlueAlpha">A destination for tightly packed pixels.</param>
    /// <param name="cancellationToken">Cancels header scanning and rendering.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <remarks>
    /// Unscaled unsigned bytes map directly to display values. Other samples are calibrated and mapped linearly
    /// between the plane's finite extrema. Constant planes render as black. Undefined and infinite values
    /// render as transparent black. This preview does not transform coordinates or flip rows.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> redGreenBlueAlpha, CancellationToken cancellationToken) =>
        Render(source, redGreenBlueAlpha, null, null, cancellationToken);

    /// <summary>Renders the selected image plane using the default grayscale projection.</summary>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="redGreenBlueAlpha">A destination for tightly packed pixels in storage order.</param>
    /// <param name="selection">The header data unit and plane to render.</param>
    /// <param name="cancellationToken">Cancels header scanning and rendering.</param>
    /// <returns>The decoded dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> redGreenBlueAlpha, FitsImageSelection selection, CancellationToken cancellationToken) =>
        Render(source, redGreenBlueAlpha, selection, null, cancellationToken);

    /// <summary>Renders the selected image plane using caller-chosen black and white points.</summary>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="redGreenBlueAlpha">A destination for tightly packed pixels in storage order.</param>
    /// <param name="selection">The header data unit and plane to render.</param>
    /// <param name="window">The finite physical values displayed as black and white.</param>
    /// <param name="cancellationToken">Cancels header scanning and rendering.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The window endpoints are not finite and increasing.</exception>
    public static ImageSize Decode(
        ReadOnlySpan<byte> source,
        Span<byte> redGreenBlueAlpha,
        FitsImageSelection selection,
        FitsPreviewWindow window,
        CancellationToken cancellationToken)
    {
        if (!double.IsFinite(window.Black) || !double.IsFinite(window.White))
        {
            throw new ArgumentOutOfRangeException(nameof(window), "FITS preview window bounds must be finite.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window.White, window.Black, nameof(window));
        return Render(source, redGreenBlueAlpha, selection, window, cancellationToken);
    }

    /// <summary>Reads the first plane's stored bits without rescaling or replacing undefined values.</summary>
    /// <typeparam name="T">The exact managed sample type: byte, short, int, long, float or double.</typeparam>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="destination">A span that can hold the complete plane in storage order.</param>
    /// <param name="cancellationToken">Cancels header scanning and reading.</param>
    /// <returns>The decoded image metadata.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FitsImageInformation ReadRaw<T>(ReadOnlySpan<byte> source, Span<T> destination, CancellationToken cancellationToken)
        where T : unmanaged =>
        ReadNative(source, destination, null, cancellationToken);

    /// <summary>Reads stored bits of the chosen plane without rescaling or replacing undefined values.</summary>
    /// <typeparam name="T">The exact managed sample type: byte, short, int, long, float or double.</typeparam>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="destination">A span that can hold the complete plane in storage order.</param>
    /// <param name="selection">The header data unit and plane to read.</param>
    /// <param name="cancellationToken">Cancels header scanning and reading.</param>
    /// <returns>The decoded image metadata.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FitsImageInformation ReadRaw<T>(
        ReadOnlySpan<byte> source,
        Span<T> destination,
        FitsImageSelection selection,
        CancellationToken cancellationToken)
        where T : unmanaged =>
        ReadNative(source, destination, selection, cancellationToken);

    /// <summary>Reads the first image plane as calibrated binary64 values.</summary>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="destination">A span that can hold the complete plane in storage order.</param>
    /// <param name="cancellationToken">Cancels header scanning and reading.</param>
    /// <returns>The decoded image metadata.</returns>
    /// <remarks>Undefined samples become NaN. Use raw samples to preserve integer precision beyond binary64.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FitsImageInformation ReadPhysical(ReadOnlySpan<byte> source, Span<double> destination, CancellationToken cancellationToken) =>
        ReadCalibrated(source, destination, null, cancellationToken);

    /// <summary>Reads the selected image plane as calibrated binary64 values.</summary>
    /// <param name="source">The complete FITS file.</param>
    /// <param name="destination">A span that can hold the complete plane in storage order.</param>
    /// <param name="selection">The header data unit and plane to read.</param>
    /// <param name="cancellationToken">Cancels header scanning and reading.</param>
    /// <returns>The decoded image metadata.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FitsImageInformation ReadPhysical(
        ReadOnlySpan<byte> source,
        Span<double> destination,
        FitsImageSelection selection,
        CancellationToken cancellationToken) =>
        ReadCalibrated(source, destination, selection, cancellationToken);

    /// <summary>Writes opaque grayscale pixels as a FITS unsigned-byte primary image.</summary>
    /// <param name="redGreenBlueAlpha">The tightly packed pixels. The red, green, and blue channels must match.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="cancellationToken">Cancels pixel validation and writing.</param>
    /// <exception cref="ArgumentException">A pixel has color or transparency that cannot round trip.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        FitsImageWriter.WriteGrayscale(redGreenBlueAlpha, size, destination, cancellationToken);

    /// <summary>Writes a FITS primary array without converting any sample bits.</summary>
    /// <typeparam name="T">The exact native sample type: byte, short, int, long, float or double.</typeparam>
    /// <param name="samples">The array in storage order, with the first axis varying fastest.</param>
    /// <param name="axes">The dimension lengths. Empty axes and samples write a header-only primary.</param>
    /// <param name="scaling">The optional calibration metadata, or identity if not needed.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeSamples<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        FitsScaling scaling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
        where T : unmanaged =>
        FitsImageWriter.WriteSamples(samples, axes, scaling, destination, false, cancellationToken);

    /// <summary>Appends an uncompressed FITS IMAGE extension after an existing primary or extension.</summary>
    /// <typeparam name="T">The exact native sample type: byte, short, int, long, float or double.</typeparam>
    /// <param name="samples">The native array in FITS storage order.</param>
    /// <param name="axes">The dimension lengths, with the first axis varying fastest.</param>
    /// <param name="scaling">The optional calibration metadata, or identity if not needed.</param>
    /// <param name="destination">The output buffer writer positioned at the next logical FITS block.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeImageExtension<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        FitsScaling scaling,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
        where T : unmanaged =>
        FitsImageWriter.WriteSamples(samples, axes, scaling, destination, true, cancellationToken);

    /// <summary>Writes a lossless FITS image with full-width tiles and an empty primary header data unit.</summary>
    /// <typeparam name="T">The exact native sample type: byte, short, int, long, float or double.</typeparam>
    /// <param name="samples">The full native array, with the first axis varying fastest.</param>
    /// <param name="axes">The nonempty image's dimensions.</param>
    /// <param name="scaling">The image calibration, or identity.</param>
    /// <param name="compression">Gzip, shuffled gzip, Rice or HCOMPRESS for byte, short and int, or PLIO for nonnegative integer masks.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeTiledSamples<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        FitsScaling scaling,
        FitsTileCompression compression,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
        where T : unmanaged =>
        FitsTileWriter.Write(samples, axes, scaling, new(compression, true, 0, null), destination, cancellationToken);

    /// <summary>Writes a FITS image with the chosen absolute HCOMPRESS quantization step.</summary>
    /// <typeparam name="T">The exact native sample type: byte, short or int.</typeparam>
    /// <param name="samples">The native array, with the first axis varying fastest.</param>
    /// <param name="axes">The dimensions of the nonempty image.</param>
    /// <param name="scaling">The original physical calibration, or identity.</param>
    /// <param name="options">The HCOMPRESS quantization options.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeHCompressedSamples<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        FitsScaling scaling,
        FitsHCompressOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
        where T : unmanaged =>
        FitsTileWriter.Write(samples, axes, scaling, new(FitsTileCompression.HCompress, true, options.Scale, null), destination, cancellationToken);

    /// <summary>Appends a lossless FITS tiled-image extension with full-width tiles.</summary>
    /// <typeparam name="T">The exact native sample type: byte, short, int, long, float or double.</typeparam>
    /// <param name="samples">The full native array, with the first axis varying fastest.</param>
    /// <param name="axes">The nonempty image's dimensions.</param>
    /// <param name="scaling">The image calibration, or identity.</param>
    /// <param name="compression">Gzip, shuffled gzip, Rice or HCOMPRESS for byte, short and int, or PLIO for nonnegative integer masks.</param>
    /// <param name="destination">The output positioned at the next logical FITS block.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeTiledImageExtension<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        FitsScaling scaling,
        FitsTileCompression compression,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
        where T : unmanaged =>
        FitsTileWriter.Write(samples, axes, scaling, new(compression, false, 0, null), destination, cancellationToken);

    /// <summary>Appends a FITS image extension with the chosen absolute HCOMPRESS quantization step.</summary>
    /// <typeparam name="T">The exact native sample type: byte, short or int.</typeparam>
    /// <param name="samples">The native array in FITS storage order.</param>
    /// <param name="axes">The dimensions of the nonempty image.</param>
    /// <param name="scaling">The original physical calibration, or identity.</param>
    /// <param name="options">The HCOMPRESS quantization options.</param>
    /// <param name="destination">The output positioned at the next logical FITS block.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeHCompressedImageExtension<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        FitsScaling scaling,
        FitsHCompressOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
        where T : unmanaged =>
        FitsTileWriter.Write(samples, axes, scaling, new(FitsTileCompression.HCompress, false, options.Scale, null), destination, cancellationToken);

    /// <summary>Writes a FITS file with quantized floating-point tiles and lossless fallback tiles.</summary>
    /// <typeparam name="T">The original floating-point sample type, either float or double.</typeparam>
    /// <param name="samples">The samples in FITS axis order.</param>
    /// <param name="axes">The image extents, with the first axis varying fastest.</param>
    /// <param name="scaling">The original image calibration.</param>
    /// <param name="compression">Rice, GZIP_1, GZIP_2, or HCOMPRESS with lossless coefficients.</param>
    /// <param name="options">The fixed quantization step and optional dithering settings.</param>
    /// <param name="destination">The output FITS buffer writer.</param>
    /// <param name="cancellationToken">Cancels compression and writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeQuantizedSamples<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        FitsScaling scaling,
        FitsTileCompression compression,
        FitsQuantizedEncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
        where T : unmanaged =>
        FitsTileWriter.Write(samples, axes, scaling, new(compression, true, 0, options), destination, cancellationToken);

    /// <summary>Appends a FITS image extension containing quantized floating-point tiles.</summary>
    /// <typeparam name="T">The original floating-point sample type, either float or double.</typeparam>
    /// <param name="samples">The samples in FITS axis order.</param>
    /// <param name="axes">The image extents, with the first axis varying fastest.</param>
    /// <param name="scaling">The original image calibration.</param>
    /// <param name="compression">Rice, GZIP_1, GZIP_2, or HCOMPRESS with lossless coefficients.</param>
    /// <param name="options">The fixed quantization step and optional dithering settings.</param>
    /// <param name="destination">The FITS buffer writer already containing a primary header.</param>
    /// <param name="cancellationToken">Cancels compression and writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeQuantizedImageExtension<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        FitsScaling scaling,
        FitsTileCompression compression,
        FitsQuantizedEncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
        where T : unmanaged =>
        FitsTileWriter.Write(samples, axes, scaling, new(compression, false, 0, options), destination, cancellationToken);

    /// <summary>Recognizes the FITS primary header value indicator.</summary>
    /// <param name="source">The available input bytes.</param>
    /// <returns>Whether the source starts with a FITS primary header data unit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => source.StartsWith("SIMPLE  = "u8);

    /// <summary>Checks the red-green-blue-alpha destination and renders the requested plane.</summary>
    /// <param name="source">The FITS file.</param>
    /// <param name="redGreenBlueAlpha">The caller's packed RGBA8 buffer.</param>
    /// <param name="selection">The header data unit and plane, or the default image.</param>
    /// <param name="window">An explicit physical-value range, or automatic projection.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The image dimensions.</returns>
    private static ImageSize Render(
        ReadOnlySpan<byte> source,
        Span<byte> redGreenBlueAlpha,
        FitsImageSelection? selection,
        FitsPreviewWindow? window,
        CancellationToken cancellationToken)
    {
        var layout = FitsRasterLayout.Find(source, selection, cancellationToken);
        var information = layout.Information;
        var bytes = information.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(redGreenBlueAlpha.Length, bytes, nameof(redGreenBlueAlpha));
        if (layout.Tiles is not { } tiles)
        {
            FitsImagePreview.Render(source.Slice(layout.Offset, layout.Length), redGreenBlueAlpha[..bytes], information, window, cancellationToken);
            return information.Size;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(layout.Length);
        try
        {
            var plane = buffer.AsSpan(0, layout.Length);
            FitsTileRaster.Read(source, plane, information, tiles, false, cancellationToken);
            FitsImagePreview.Render(plane, redGreenBlueAlpha[..bytes], information, window, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return information.Size;
    }

    /// <summary>Copies one bounded plane to its native typed representation.</summary>
    /// <typeparam name="T">The exact managed sample type.</typeparam>
    /// <param name="source">The FITS file.</param>
    /// <param name="destination">The caller's native sample buffer.</param>
    /// <param name="selection">The header data unit and plane, or the default image.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The selected image metadata.</returns>
    /// <exception cref="ArgumentException">The destination sample type differs from the stored type.</exception>
    private static FitsImageInformation ReadNative<T>(
        ReadOnlySpan<byte> source,
        Span<T> destination,
        FitsImageSelection? selection,
        CancellationToken cancellationToken)
        where T : unmanaged
    {
        var layout = FitsRasterLayout.Find(source, selection, cancellationToken);
        var information = layout.Information;
        if (information.SampleType != FitsSampleStorage.Of<T>())
        {
            throw new ArgumentException("The destination's sample type does not match FITS BITPIX.", nameof(destination));
        }

        var width = FitsSampleStorage.Width(information.SampleType);
        var count = layout.Length / width;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, count, nameof(destination));
        var output = MemoryMarshal.AsBytes(destination[..count]);
        if (layout.Tiles is { } tiles)
        {
            var native = tiles.Quantization.Enabled || tiles.Compression is FitsTileCompression.Plio or FitsTileCompression.HCompress;
            FitsTileRaster.Read(source, output, information, tiles, native, cancellationToken);
            if (!native)
            {
                CopyNative(output, output, width, cancellationToken);
            }
        }
        else
        {
            CopyNative(source.Slice(layout.Offset, layout.Length), output, width, cancellationToken);
        }

        return information;
    }

    /// <summary>Copies samples in bounded chunks to retain responsive cancellation.</summary>
    /// <param name="source">The plane's exact FITS bytes.</param>
    /// <param name="destination">The exact native byte buffer.</param>
    /// <param name="width">The width of one sample in bytes.</param>
    /// <param name="cancellationToken">Cancels sample copying.</param>
    private static void CopyNative(ReadOnlySpan<byte> source, Span<byte> destination, int width, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, FitsSampleStorage.BatchBytes);
            FitsSampleStorage.Copy(source[..length], destination[..length], width);
            source = source[length..];
            destination = destination[length..];
        }
    }

    /// <summary>Checks the output capacity and applies the selected array's calibration.</summary>
    /// <param name="source">The FITS file.</param>
    /// <param name="destination">The caller's calibrated sample buffer.</param>
    /// <param name="selection">The header data unit and plane, or the default image.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The selected image metadata.</returns>
    private static FitsImageInformation ReadCalibrated(
        ReadOnlySpan<byte> source,
        Span<double> destination,
        FitsImageSelection? selection,
        CancellationToken cancellationToken)
    {
        var layout = FitsRasterLayout.Find(source, selection, cancellationToken);
        var information = layout.Information;
        var count = layout.Length / FitsSampleStorage.Width(information.SampleType);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, count, nameof(destination));
        if (layout.Tiles is not { } tiles)
        {
            FitsPhysicalSamples.Read(source.Slice(layout.Offset, layout.Length), destination[..count], information, cancellationToken);
            return information;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(layout.Length);
        try
        {
            var plane = buffer.AsSpan(0, layout.Length);
            FitsTileRaster.Read(source, plane, information, tiles, false, cancellationToken);
            FitsPhysicalSamples.Read(plane, destination[..count], information, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return information;
    }
}
