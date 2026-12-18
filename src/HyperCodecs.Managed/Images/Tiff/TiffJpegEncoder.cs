// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes baseline JPEG strips and tiles under TIFF Technical Note 2.</summary>
internal static class TiffJpegEncoder
{
    /// <summary>The approximate number of pixels per independently decodable strip.</summary>
    private const int TargetStripPixels = 65_536;

    /// <summary>Limits strip height so the output provides useful random access even on narrow pages.</summary>
    private const int MaximumStripRows = 256;

    /// <summary>Appends one classic TIFF page using a shared table set and independent baseline JPEG strips.</summary>
    /// <param name="raster">The complete packed source and its sampling.</param>
    /// <param name="quality">The JPEG quality from 1 to 100.</param>
    /// <param name="destination">The forward-only TIFF writer.</param>
    /// <param name="cancellationToken">Cancels compression or output.</param>
    internal static void Encode(
        JpegEncoderRaster raster,
        int quality,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        Validate(raster, ushort.MaxValue, quality, destination, cancellationToken);
        EncodeSegments(raster, StripGeometry(raster.Size, raster.Sampling), quality, destination, cancellationToken);
    }

    /// <summary>Appends one classic TIFF page using independent, fully padded baseline JPEG tiles.</summary>
    /// <param name="raster">The complete packed source and its sampling.</param>
    /// <param name="tileSize">The declared tile dimensions, each a positive multiple of 16.</param>
    /// <param name="quality">The JPEG quality from 1 to 100.</param>
    /// <param name="destination">The forward-only TIFF writer.</param>
    /// <param name="cancellationToken">Cancels compression or output.</param>
    /// <exception cref="ArgumentOutOfRangeException">A tile dimension is not an encodable TIFF tile multiple.</exception>
    internal static void EncodeTiles(JpegEncoderRaster raster, ImageSize tileSize, int quality, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        Validate(raster, int.MaxValue, quality, destination, cancellationToken);
        EncodeSegments(raster, TileGeometry(raster.Size, tileSize), quality, destination, cancellationToken);
    }

    /// <summary>Chooses an MCU-aligned strip height for the visible image.</summary>
    /// <param name="size">The validated source dimensions.</param>
    /// <param name="sampling">The JPEG component sampling.</param>
    /// <returns>The strip arrangement.</returns>
    internal static TiffGeometry StripGeometry(ImageSize size, JpegEncoderSampling sampling)
    {
        var groupHeight = sampling.Vertical * JpegDiscreteCosineTransformOrder.Side;
        var groups = Math.Clamp(TargetStripPixels / size.Width / groupHeight, 1, MaximumStripRows / groupHeight);
        return new(size, size.Width, Math.Min(size.Height, groups * groupHeight), false);
    }

    /// <summary>Checks the tile dimensions used by the classic TIFF and BigTIFF writers.</summary>
    /// <param name="size">The validated source dimensions.</param>
    /// <param name="tileSize">The stored dimensions of a JPEG frame.</param>
    /// <returns>The tile arrangement.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension does not fit an MCU-aligned TIFF tile.</exception>
    internal static TiffGeometry TileGeometry(ImageSize size, ImageSize tileSize)
    {
        if (!TiffGeometry.IsTileDimension((uint)tileSize.Width) || !TiffGeometry.IsTileDimension((uint)tileSize.Height)
            || tileSize.Width > ushort.MaxValue || tileSize.Height > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(tileSize), "TIFF JPEG tile dimensions must be positive multiples of 16, at most 65,535.");
        }

        return new(size, tileSize.Width, tileSize.Height, true);
    }

    /// <summary>Writes one baseline JPEG strip or tile using the page's shared tables (TTN2).</summary>
    /// <typeparam name="TWriter">The TIFF segment writer.</typeparam>
    /// <param name="frame">The encoded frame and its visible raster.</param>
    /// <param name="factors">The shared quantisation factors.</param>
    /// <param name="codes">The shared canonical Huffman codes.</param>
    /// <param name="writer">The compressed output.</param>
    /// <param name="cancellationToken">Cancels scan encoding.</param>
    internal static void WriteFrame<TWriter>(JpegEncoderRaster frame, ReadOnlySpan<float> factors, ReadOnlySpan<uint> codes, TWriter writer, CancellationToken cancellationToken)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        JpegEncoderMarkers.WriteAbbreviatedHeader(frame.CodedSize, frame.Sampling, writer);
        JpegEncoderMarkers.WriteScan(frame.Sampling, JpegEncoderBand.Sequential, 0, frame.Sampling.Components, writer);
        JpegEncoderScan.Write(frame, factors, codes, 0, writer, cancellationToken);
        JpegEncoderMarkers.WriteEnd(writer);
    }

    /// <summary>Checks the complete input before reserving or writing output.</summary>
    /// <param name="raster">The caller's packed source.</param>
    /// <param name="maximumWidth">The maximum visible width for the selected arrangement.</param>
    /// <param name="quality">The JPEG quality from 1 to 100.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    private static void Validate(JpegEncoderRaster raster, int maximumWidth, int quality, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var size = raster.Size;
        var pixels = raster.Pixels;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, maximumWidth, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quality);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quality, JpegEncoderTables.MaximumQuality);
        ArgumentOutOfRangeException.ThrowIfNotEqual((ulong)pixels.Length, (ulong)size.Width * (uint)size.Height * (uint)raster.Layout.BytesPerPixel, nameof(pixels));
    }

    /// <summary>Prepares one set of tables for the entire strip or tile grid.</summary>
    /// <param name="raster">The packed source.</param>
    /// <param name="geometry">The stored segment dimensions and visible raster.</param>
    /// <param name="quality">The requested quantisation quality.</param>
    /// <param name="destination">The forward-only TIFF writer.</param>
    /// <param name="cancellationToken">Cancels compression or output.</param>
    private static void EncodeSegments(JpegEncoderRaster raster, TiffGeometry geometry, int quality, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var sampling = raster.Sampling;
        var photo = sampling.Color == JpegColor.Gray ? TiffPhotometric.BlackIsZero : TiffPhotometric.LumaChroma;
        var layout = new Tiff8BitSegmentLayout(geometry, new(sampling.Horizontal, sampling.Vertical), 0, TiffCompression.Jpeg, photo);
        if (quality == JpegEncoderTables.DefaultQuality)
        {
            var defaults = new JpegTables(JpegEncoderTables.QuantisationSteps, JpegEncoderTables.QuantisationFactors);
            Write(raster, layout, defaults, destination, cancellationToken);
            return;
        }

        var count = sampling.TablePairs * JpegDiscreteCosineTransformOrder.Coefficients;
        Span<byte> steps = stackalloc byte[JpegEncoderTables.QuantisationLength];
        Span<float> factors = stackalloc float[JpegEncoderTables.QuantisationLength];
        JpegEncoderTables.CreateQuantisation(quality, steps[..count], factors[..count]);
        Write(raster, layout, new(steps, factors), destination, cancellationToken);
    }

    /// <summary>Compresses segments once before publishing their exact byte counts and offsets.</summary>
    /// <param name="raster">The complete visible source.</param>
    /// <param name="layout">The aligned strip or tile layout.</param>
    /// <param name="tables">The per-page quantisation steps and inverse factors.</param>
    /// <param name="destination">The final byte writer.</param>
    /// <param name="cancellationToken">Cancels JPEG encoding or file output.</param>
    private static void Write(
        JpegEncoderRaster raster,
        in Tiff8BitSegmentLayout layout,
        scoped JpegTables tables,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        const int StackSegmentCount = TiffDeflateRaster.StackStripCount;
        int[]? rented = null;
        TiffStripBuffer payload = default;
        var count = layout.Count;
        Span<int> lengths = count <= StackSegmentCount ? stackalloc int[StackSegmentCount] : (rented = ArrayPool<int>.Shared.Rent(count));
        try
        {
            lengths = lengths[..count];
            WriteSegments(raster, layout, tables.Factors, lengths, ref payload, cancellationToken);
            Tiff8BitSegmentDirectory.Write(layout, lengths, tables.Steps, destination, cancellationToken);
            payload.CopyTo(destination, cancellationToken);
        }
        finally
        {
            payload.Dispose();
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Writes an abbreviated baseline datastream per segment without repeating the shared tables.</summary>
    /// <param name="raster">The input pixels and sampling.</param>
    /// <param name="layout">The segment dimensions and directory parameters.</param>
    /// <param name="factors">The shared quantisation factors.</param>
    /// <param name="lengths">The byte counts of each segment, excluding alignment padding.</param>
    /// <param name="payload">The staged compressed data.</param>
    /// <param name="cancellationToken">Cancels encoding between strips or MCU rows.</param>
    private static void WriteSegments(
        JpegEncoderRaster raster,
        in Tiff8BitSegmentLayout layout,
        ReadOnlySpan<float> factors,
        Span<int> lengths,
        scoped ref TiffStripBuffer payload,
        CancellationToken cancellationToken)
    {
        var canonical = JpegEncoderTables.HuffmanCodes;
        var maximum = Tiff8BitSegmentDirectory.MaximumPayload(layout);
        var geometry = layout.Geometry;
        var writer = new TiffStripBufferWriter(ref payload);
        for (var segment = 0; segment < lengths.Length; segment++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            payload.Pad((int)(payload.Length & 1));
            var start = payload.Length;
            var rectangle = geometry.Place(segment);
            var offset = (rectangle.Y * raster.Stride) + (rectangle.X * raster.Layout.BytesPerPixel);

            // TTN2: tiles declare their full dimensions. A final strip declares only its visible rows.
            var frame = new JpegEncoderRaster(
                raster.Pixels[offset..],
                new(rectangle.Width, rectangle.Height),
                new(geometry.Width, rectangle.StoredRows),
                raster.Stride,
                raster.Sampling,
                raster.Layout);
            WriteFrame(frame, factors, canonical, writer, cancellationToken);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(payload.Length, maximum, nameof(raster));
            lengths[segment] = (int)(payload.Length - start);
        }
    }

    /// <summary>Holds the shared JPEG quantisers without copying them to managed arrays.</summary>
    /// <param name="steps">The entries serialized in DQT.</param>
    /// <param name="factors">The factors used by the forward transform.</param>
    private readonly ref struct JpegTables(ReadOnlySpan<byte> steps, ReadOnlySpan<float> factors)
    {
        /// <summary>Gets the entries serialized in DQT.</summary>
        internal ReadOnlySpan<byte> Steps { get; } = steps;

        /// <summary>Gets the factors used by the forward transform.</summary>
        internal ReadOnlySpan<float> Factors { get; } = factors;
    }
}
