// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.IffIlbm;

/// <summary>Decodes an interleaved bitmap into caller-owned RGBA storage.</summary>
internal static class IlbmImage
{
    /// <summary>The largest compressed row buffered on the stack.</summary>
    private const int StackRowBytes = 512;

    /// <summary>Decodes the standalone ILBM at its stored resolution.</summary>
    /// <param name="source">The encoded FORM.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="cancellationToken">Cancels parsing, decoding and pixel conversion.</param>
    /// <returns>The image dimensions in pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too small.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var layout = IlbmChunks.Read(source, cancellationToken);
        var header = layout.Header;
        ValidateEncoding(header);
        var outputLength = header.Size.RgbaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, outputLength, nameof(destination));

        var pixels = destination[..outputLength];
        var raster = new IlbmRaster(header, layout.GetColorMode(), source[layout.ColorMap]);
        if (header.Compression == IlbmHeader.Uncompressed)
        {
            DecodeRaw(source[layout.Body], pixels, raster, cancellationToken);
        }
        else
        {
            DecodeCompressed(source[layout.Body], pixels, raster, cancellationToken);
        }

        if (header.Mask == IlbmMask.Lasso)
        {
            IlbmLasso.Apply(pixels, header.Size, cancellationToken);
        }

        return header.Size;
    }

    /// <summary>Rejects compression and transparency techniques with no decoder.</summary>
    /// <param name="header">The encoded bitmap properties.</param>
    /// <exception cref="NotSupportedException">The compression or masking method is unsupported.</exception>
    private static void ValidateEncoding(IlbmHeader header)
    {
        if (header.Compression is not (IlbmHeader.Uncompressed or IlbmHeader.ByteRun1))
        {
            throw new NotSupportedException("Unsupported ILBM compression.");
        }

        if (header.Mask is < IlbmMask.None or > IlbmMask.Lasso)
        {
            throw new NotSupportedException("Unsupported ILBM masking technique.");
        }
    }

    /// <summary>Reads uncompressed planes directly from the BODY.</summary>
    /// <param name="body">The uncompressed planes.</param>
    /// <param name="pixels">The complete RGBA buffer.</param>
    /// <param name="raster">The raster layout and palette.</param>
    /// <param name="cancellationToken">Cancels reading and converting rows.</param>
    /// <exception cref="InvalidDataException">The BODY is not exactly the calculated raster length.</exception>
    private static void DecodeRaw(ReadOnlySpan<byte> body, Span<byte> pixels, IlbmRaster raster, CancellationToken cancellationToken)
    {
        var rowLength = raster.RowBytes;
        if (body.Length != rowLength * raster.Height)
        {
            throw new InvalidDataException("The ILBM BODY length does not match the uncompressed plane layout.");
        }

        var outputStride = raster.OutputStride;
        while (!body.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IlbmPixels.ConvertRow(body[..rowLength], pixels[..outputStride], raster, cancellationToken);
            body = body[rowLength..];
            pixels = pixels[outputStride..];
        }
    }

    /// <summary>Decodes compressed planes using one reusable row buffer.</summary>
    /// <param name="body">The compressed planes.</param>
    /// <param name="pixels">The complete RGBA buffer.</param>
    /// <param name="raster">The raster layout and palette.</param>
    /// <param name="cancellationToken">Cancels reading and converting rows.</param>
    private static void DecodeCompressed(ReadOnlySpan<byte> body, Span<byte> pixels, IlbmRaster raster, CancellationToken cancellationToken)
    {
        var rowLength = raster.RowBytes;
        var rented = rowLength > StackRowBytes ? ArrayPool<byte>.Shared.Rent(rowLength) : null;
        Span<byte> row = rented is null ? stackalloc byte[StackRowBytes] : rented;
        try
        {
            DecodeByteRuns(body, pixels, row[..rowLength], raster, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Expands every plane in a row before converting its pixels.</summary>
    /// <param name="body">The compressed planes.</param>
    /// <param name="pixels">The complete RGBA buffer.</param>
    /// <param name="row">The temporary storage for one expanded row.</param>
    /// <param name="raster">The raster layout and palette.</param>
    /// <param name="cancellationToken">Cancels expansion and conversion.</param>
    private static void DecodeByteRuns(ReadOnlySpan<byte> body, Span<byte> pixels, Span<byte> row, IlbmRaster raster, CancellationToken cancellationToken)
    {
        var offset = 0;
        var planeBytes = raster.Header.PlaneBytes;
        var outputStride = raster.OutputStride;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var planeOffset = 0; planeOffset < row.Length; planeOffset += planeBytes)
            {
                IlbmByteRuns.Expand(body, ref offset, row.Slice(planeOffset, planeBytes), cancellationToken);
            }

            IlbmPixels.ConvertRow(row, pixels[..outputStride], raster, cancellationToken);
            pixels = pixels[outputStride..];
        }

        IlbmByteRuns.ValidateEnd(body[offset..], cancellationToken);
    }
}
