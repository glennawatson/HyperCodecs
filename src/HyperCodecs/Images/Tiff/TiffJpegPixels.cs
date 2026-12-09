// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Tiff;

/// <summary>Decodes independently coded strips and tiles under TIFF Technical Note 2.</summary>
internal static class TiffJpegPixels
{
    /// <summary>Writes the whole JPEG-compressed page in stored row and column order.</summary>
    /// <param name="source">The TIFF file.</param>
    /// <param name="layout">The selected TIFF page layout.</param>
    /// <param name="output">The packed RGBA8 output.</param>
    /// <param name="cancellationToken">Cancels segment decoding and row placement.</param>
    /// <exception cref="InvalidDataException">JPEG segments on the page use different coding processes.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, TiffPageLayout layout, Span<byte> output, CancellationToken cancellationToken)
    {
        TiffJpegPixelsSegmentState state = default;
        try
        {
            for (var segment = 0; segment < layout.Segments; segment++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var encoded = layout.EncodedSegment(source, segment, 0);
                DecodeSegment(encoded, layout.Geometry, layout.Jpeg, segment, output, ref state, cancellationToken);
            }
        }
        finally
        {
            state.Dispose();
        }
    }

    /// <summary>Validates and decodes one independent JPEG segment in either TIFF reader.</summary>
    /// <param name="encoded">The complete encoded segment.</param>
    /// <param name="geometry">The strip or tile grid.</param>
    /// <param name="jpeg">The TIFF color interpretation and optional shared tables.</param>
    /// <param name="segment">The row-major index in the grid.</param>
    /// <param name="output">The packed red-green-blue-alpha page.</param>
    /// <param name="state">The page's process and optional tile scratch.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void DecodeSegment(
        ReadOnlySpan<byte> encoded,
        TiffGeometry geometry,
        TiffJpegLayout jpeg,
        int segment,
        Span<byte> output,
        ref TiffJpegPixelsSegmentState state,
        CancellationToken cancellationToken)
    {
        var rectangle = geometry.Place(segment);
        var header = ReadHeader(encoded, geometry, jpeg, rectangle.StoredRows, cancellationToken);
        state.CheckProcess(header.Process);
        var pageWidth = geometry.Size.Width;
        var bytes = header.Size.RedGreenBlueAlphaByteCount;
        if (geometry.Width == pageWidth && rectangle.Height == rectangle.StoredRows)
        {
            var offset = rectangle.Y * pageWidth * ImageSize.PixelBytes;
            JpegImage.DecodeFrame(encoded, output.Slice(offset, bytes), header, jpeg.Tables, cancellationToken);
            return;
        }

        var pixels = state.Tile(bytes);
        JpegImage.DecodeFrame(encoded, pixels, header, jpeg.Tables, cancellationToken);
        CopyVisibleRows(pixels, output, pageWidth, header.Size.Width, rectangle, cancellationToken);
    }

    /// <summary>Checks a segment's JPEG header against its TIFF geometry and color fields.</summary>
    /// <param name="encoded">The JPEG bytes for one spatial segment.</param>
    /// <param name="geometry">The strip or tile grid.</param>
    /// <param name="jpeg">The TIFF color interpretation.</param>
    /// <param name="rows">The segment's encoded row count rather than its clipped height.</param>
    /// <param name="cancellationToken">Cancels marker parsing.</param>
    /// <returns>The frame header with its color determined by the TIFF directory.</returns>
    /// <exception cref="InvalidDataException">The JPEG framing or layout is inconsistent with the TIFF fields.</exception>
    /// <exception cref="NotSupportedException">The JPEG does not use a supported sequential process.</exception>
    private static JpegHeader ReadHeader(ReadOnlySpan<byte> encoded, TiffGeometry geometry, TiffJpegLayout jpeg, int rows, CancellationToken cancellationToken)
    {
        // TIFF Technical Note 2, "Basic representation": a segment starts with SOI and ends with EOI.
        if (!encoded.EndsWith([byte.MaxValue, (byte)JpegMarker.EndOfImage]))
        {
            throw new InvalidDataException("A TIFF JPEG segment must end with EOI.");
        }

        var header = JpegHeader.Read(encoded, sizeOnly: false, cancellationToken);
        if (header.Size != new ImageSize(geometry.Width, rows) || header.Components != jpeg.Components
            || header.Precision != TiffSampleLayout.ByteBits || header.DnlMarkerEnd != 0)
        {
            throw new InvalidDataException("The JPEG frame does not agree with the TIFF segment dimensions or samples.");
        }

        if (header.Process is not (JpegMarker.StartOfFrame0 or JpegMarker.StartOfFrame1 or JpegMarker.StartOfFrame3))
        {
            throw new NotSupportedException("TIFF JPEG requires a supported sequential JPEG process.");
        }

        CheckSampling(encoded, header, jpeg.Sampling);
        if (header.Process != JpegMarker.StartOfFrame3)
        {
            CheckDiscreteCosineTransformGeometry(geometry, jpeg.Sampling);
        }

        // TTN2 makes the TIFF photometric field authoritative; ignore Adobe APP14 and component names.
        return header with { Color = jpeg.Color };
    }

    /// <summary>Requires JPEG sampling to agree with the TIFF photometric and subsampling declarations.</summary>
    /// <param name="encoded">The JPEG bytes containing the frame header.</param>
    /// <param name="header">The decoded frame header.</param>
    /// <param name="luma">The horizontal and vertical factors required for the first component.</param>
    /// <exception cref="InvalidDataException">A frame sampling factor disagrees with the TIFF declarations.</exception>
    private static void CheckSampling(ReadOnlySpan<byte> encoded, in JpegHeader header, ImageSize luma)
    {
        var sampling = (luma.Width << JpegHeader.NibbleBits) | luma.Height;
        const int FullSampling = (1 << JpegHeader.NibbleBits) | 1;
        var descriptors = encoded[header.ComponentsOffset..];
        for (var index = 0; index < header.Components; index++)
        {
            if (descriptors[1] != sampling)
            {
                throw new InvalidDataException("JPEG sampling factors do not match the TIFF subsampling.");
            }

            sampling = FullSampling;
            descriptors = descriptors[JpegHeader.ComponentBytes..];
        }
    }

    /// <summary>Checks the TTN2 alignment of discrete cosine transform tiles and nonfinal strips to interleaved MCU boundaries.</summary>
    /// <param name="geometry">The stored strip or tile geometry.</param>
    /// <param name="sampling">The horizontal and vertical factors of the largest component.</param>
    /// <exception cref="InvalidDataException">A tile or nonfinal strip does not contain complete MCUs.</exception>
    private static void CheckDiscreteCosineTransformGeometry(TiffGeometry geometry, ImageSize sampling)
    {
        if ((geometry.Tiled && geometry.Width % (sampling.Width * JpegDiscreteCosineTransformOrder.Side) != 0)
            || ((geometry.Tiled || geometry.Down > 1) && geometry.Height % (sampling.Height * JpegDiscreteCosineTransformOrder.Side) != 0))
        {
            throw new InvalidDataException("A DCT-compressed TIFF strip or tile is not MCU-aligned.");
        }
    }

    /// <summary>Copies visible tile rows while leaving right and bottom padding out of the page.</summary>
    /// <param name="tile">The fully decoded JPEG tile.</param>
    /// <param name="output">The packed red-green-blue-alpha page.</param>
    /// <param name="pageWidth">The page width in pixels.</param>
    /// <param name="tileWidth">The stored tile width in pixels.</param>
    /// <param name="rectangle">The visible tile rectangle.</param>
    /// <param name="cancellationToken">Cancels tile row copying.</param>
    private static void CopyVisibleRows(Span<byte> tile, Span<byte> output, int pageWidth, int tileWidth, TiffSegmentRectangle rectangle, CancellationToken cancellationToken)
    {
        var rowBytes = rectangle.Width * ImageSize.PixelBytes;
        for (var row = 0; row < rectangle.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = row * tileWidth * ImageSize.PixelBytes;
            var destination = (((rectangle.Y + row) * pageWidth) + rectangle.X) * ImageSize.PixelBytes;
            tile.Slice(input, rowBytes).CopyTo(output[destination..]);
        }
    }
}
