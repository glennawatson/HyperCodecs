// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Tiff;

/// <summary>Reads the planar and interleaved sample grids of a non-JPEG luma-chroma page.</summary>
internal static class TiffLumaChromaPixels
{
    /// <summary>Decodes one page using the output for luma and a compact workspace for subsampled chroma.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The validated page geometry and coding.</param>
    /// <param name="output">The packed red-green-blue-alpha destination for the page.</param>
    /// <param name="token">Cancels segment decoding or color conversion.</param>
    /// <exception cref="InvalidDataException">The required workspace is too large.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, TiffPageLayout layout, Span<byte> output, CancellationToken token)
    {
        var size = layout.Geometry.Size;
        var sampling = layout.Chroma.Sampling;
        var direct = layout.Coding.Compression == TiffCompression.Uncompressed && !layout.Coding.LeastSignificantBitFirst && !layout.Samples.HorizontalPredictor;
        var scratchBytes = direct ? 0 : TiffLumaChromaSegmentSize.Measure(layout.Geometry.Width, layout.Geometry.Height, sampling, layout.Samples.Planar, 0).Length;
        var workspace = TiffLumaChromaWorkspace.Measure(size, layout.Chroma, scratchBytes);
        var rented = workspace.Length == 0 ? null : ArrayPool<byte>.Shared.Rent(workspace.Length);
        try
        {
            var work = rented.AsSpan(0, workspace.Length);
            var raster = workspace.Raster(output, work);
            ReadSegments(source, layout, raster, work[workspace.ChromaBytes..], direct, token);
            if (!raster.FullChroma || layout.Samples.Planar)
            {
                TiffLumaChromaReconstruction.Convert(raster, token);
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Unpacks each independently encoded segment exactly once.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The page geometry and segment ranges.</param>
    /// <param name="raster">The destination sample grids.</param>
    /// <param name="scratch">One reusable decoded segment.</param>
    /// <param name="direct">Whether stored samples can be read without copying or prediction.</param>
    /// <param name="token">Cancels the segment loop or compression.</param>
    private static void ReadSegments(
        ReadOnlySpan<byte> source,
        TiffPageLayout layout,
        scoped TiffLumaChromaRaster raster,
        scoped Span<byte> scratch,
        bool direct,
        CancellationToken token)
    {
        using var zlib = new BoundedZlibSession(TiffCompression.IsDeflate(layout.Coding.Compression));
        for (var index = 0; index < layout.Segments; index++)
        {
            var rectangle = layout.Geometry.Place(index);
            for (var plane = 0; plane < layout.Samples.Planes; plane++)
            {
                token.ThrowIfCancellationRequested();
                var dimensions = TiffLumaChromaSegmentSize.Measure(layout.Geometry.Width, rectangle.StoredRows, layout.Chroma.Sampling, layout.Samples.Planar, plane);
                var bytes = layout.EncodedSegment(source, index, plane);
                var samples = direct ? ReadDirect(bytes, dimensions.Length) : Expand(bytes, layout, dimensions, scratch, zlib, token);
                if (layout.Samples.Planar)
                {
                    TiffLumaChromaSamples.WritePlane(samples, dimensions.Width, rectangle, raster, plane, token);
                }
                else
                {
                    TiffLumaChromaSamples.WriteUnits(samples, dimensions.Width, rectangle, raster, token);
                }
            }
        }
    }

    /// <summary>Checks that an uncompressed strip or tile has all required samples.</summary>
    /// <param name="bytes">The complete encoded range.</param>
    /// <param name="length">The required unpacked length.</param>
    /// <returns>The sample bytes without trailer padding.</returns>
    /// <exception cref="InvalidDataException">The segment does not hold all required samples.</exception>
    private static ReadOnlySpan<byte> ReadDirect(ReadOnlySpan<byte> bytes, int length) => length <= bytes.Length
        ? bytes[..length]
        : throw new InvalidDataException("Truncated uncompressed TIFF YCbCr segment.");

    /// <summary>Expands one segment and reverses the predictor when present.</summary>
    /// <param name="encoded">The bytes from the file.</param>
    /// <param name="layout">The selected page layout.</param>
    /// <param name="dimensions">The compressed row geometry.</param>
    /// <param name="scratch">The reusable output of decompression.</param>
    /// <param name="zlib">The operation's inflater.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The decompressed sample bytes.</returns>
    private static ReadOnlySpan<byte> Expand(
        ReadOnlySpan<byte> encoded,
        scoped TiffPageLayout layout,
        TiffLumaChromaSegmentSize dimensions,
        Span<byte> scratch,
        BoundedZlibSession zlib,
        CancellationToken token)
    {
        var samples = scratch[..dimensions.Length];
        var format = layout.Coding with { Rows = dimensions.Rows };
        TiffCompression.Decode(encoded, samples, format, zlib, token);
        if (layout.Samples.HorizontalPredictor)
        {
            TiffPredictor.Reverse(samples, dimensions.RowBytes, layout.Samples, token);
        }

        return samples;
    }
}
