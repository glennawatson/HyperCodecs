// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.SunRaster;

/// <summary>Decodes raw and byte-encoded Sun rasterfiles.</summary>
internal static class SunRasterImage
{
    /// <summary>The largest expanded row kept on the stack.</summary>
    private const int StackRowBytes = 1024;

    /// <summary>Writes the raster as opaque, tightly packed, top-down RGBA8.</summary>
    /// <param name="source">The encoded rasterfile.</param>
    /// <param name="destination">The buffer for the packed pixels.</param>
    /// <param name="cancellationToken">Cancels header parsing and image decoding.</param>
    /// <returns>The dimensions of the decoded image.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer cannot hold the image.</exception>
    /// <exception cref="InvalidDataException">The rasterfile data is incomplete or malformed.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var header = SunRasterHeader.Read(source, cancellationToken);
        var outputLength = header.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, outputLength, nameof(destination));

        var payload = source[SunRasterHeader.HeaderBytes..];
        if (header.MapLength > payload.Length || header.DataLength > payload.Length - header.MapLength)
        {
            throw new InvalidDataException("Truncated Sun rasterfile colour map or image data.");
        }

        Span<uint> palette = stackalloc uint[SunRasterPixels.MaximumColors];

        // Direct colour pixels have all three channels and do not use the indexed colour map.
        var colors = header.Depth <= SunRasterHeader.ByteDepth ? SunRasterPixels.FillPalette(payload[..header.MapLength], header.Depth, palette) : 0;
        var data = payload.Slice(header.MapLength, header.DataLength);
        var pixels = MemoryMarshal.Cast<byte, uint>(destination[..outputLength]);
        if (header.Encoding == SunRasterHeader.ByteEncoded)
        {
            DecodeByteEncoded(data, pixels, header, palette[..colors], cancellationToken);
        }
        else
        {
            DecodeRaw(data, pixels, header, palette[..colors], cancellationToken);
        }

        return header.Size;
    }

    /// <summary>Converts raw rows without an intermediate buffer.</summary>
    /// <param name="source">The stored rows, including padding.</param>
    /// <param name="pixels">The packed RGBA pixels to fill.</param>
    /// <param name="header">The stored scanline layout.</param>
    /// <param name="palette">The valid entries for indexed images.</param>
    /// <param name="cancellationToken">Cancels scanline conversion.</param>
    private static void DecodeRaw(ReadOnlySpan<byte> source, Span<uint> pixels, SunRasterHeader header, ReadOnlySpan<uint> palette, CancellationToken cancellationToken)
    {
        var width = header.Size.Width;
        for (var row = 0; row < header.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SunRasterPixels.ConvertRow(source.Slice(row * header.RowBytes, header.RowBytes), pixels.Slice(row * width, width), header, palette);
        }
    }

    /// <summary>Expands byte runs one scanline at a time.</summary>
    /// <param name="source">The declared byte-encoded raster.</param>
    /// <param name="pixels">The packed RGBA pixels to fill.</param>
    /// <param name="header">The stored scanline layout.</param>
    /// <param name="palette">The valid entries for indexed images.</param>
    /// <param name="cancellationToken">Cancels expansion and conversion.</param>
    /// <exception cref="InvalidDataException">The encoding does not fit the declared image dimensions.</exception>
    private static void DecodeByteEncoded(ReadOnlySpan<byte> source, Span<uint> pixels, SunRasterHeader header, ReadOnlySpan<uint> palette, CancellationToken cancellationToken)
    {
        byte[]? rented = null;
        Span<byte> row = header.RowBytes <= StackRowBytes
            ? stackalloc byte[header.RowBytes]
            : (rented = ArrayPool<byte>.Shared.Rent(header.RowBytes)).AsSpan(0, header.RowBytes);
        try
        {
            var runs = new SunRasterByteRuns(source);
            var width = header.Size.Width;
            for (var index = 0; index < header.Size.Height; index++)
            {
                runs.ReadRow(row, cancellationToken);
                SunRasterPixels.ConvertRow(row, pixels.Slice(index * width, width), header, palette);
            }

            if (!runs.IsComplete)
            {
                throw new InvalidDataException("Sun rasterfile byte encoding exceeds the image dimensions.");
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
}
