// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Reconstructs chroma from centered or cosited sample positions and converts the page to RGBA8.</summary>
internal static class TiffLumaChromaReconstruction
{
    /// <summary>The staging offset of red chroma in a full-chroma pixel.</summary>
    private const int ChromaRedChannel = 2;

    /// <summary>The half-pixel coordinate shift for horizontal sampling by two.</summary>
    private const int HalfSamplingShift = 2;

    /// <summary>Uses bilinear chroma interpolation across the full image, including strip and tile boundaries.</summary>
    /// <param name="raster">The staged code values and destination pixels.</param>
    /// <param name="token">Cancels conversion between rows.</param>
    internal static void Convert(scoped TiffLumaChromaRaster raster, CancellationToken token)
    {
        var matrix = raster.Format.Matrix;
        var stride = raster.Size.Width * ImageSize.PixelBytes;
        if (raster.FullChroma)
        {
            for (var row = 0; row < raster.Size.Height; row++)
            {
                token.ThrowIfCancellationRequested();
                ConvertFullRow(raster.Pixels.Slice(row * stride, stride), matrix);
            }

            return;
        }

        var (sampling, centered, _) = raster.Format;
        var horizontal = Axis.Create(sampling.Width, raster.ChromaSize.Width, centered);
        var vertical = Axis.Create(sampling.Height, raster.ChromaSize.Height, centered);
        for (var row = 0; row < raster.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            ConvertSampledRow(raster, row, horizontal, vertical.At(row), matrix);
        }
    }

    /// <summary>Converts a staged row with one chroma pair for each luma sample.</summary>
    /// <param name="pixels">The in-place staging and output row.</param>
    /// <param name="matrix">The luma-chroma-to-red-green-blue conversion.</param>
    private static void ConvertFullRow(Span<byte> pixels, in TiffLumaChromaMatrix matrix)
    {
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = pixels[offset..];
            TiffLumaChromaMatrix.Write(matrix, pixel[0], pixel[1], pixel[ChromaRedChannel], pixel);
        }
    }

    /// <summary>Reconstructs one luma row from two neighboring global chroma rows.</summary>
    /// <param name="raster">The packed and compact sample grids.</param>
    /// <param name="row">The output row index.</param>
    /// <param name="horizontal">The horizontal sample positions.</param>
    /// <param name="vertical">The vertical interpolation for this row.</param>
    /// <param name="matrix">The luma-chroma-to-red-green-blue conversion.</param>
    private static void ConvertSampledRow(scoped TiffLumaChromaRaster raster, int row, in Axis horizontal, Position vertical, in TiffLumaChromaMatrix matrix)
    {
        var width = raster.ChromaSize.Width;
        var top = vertical.Lower * width;
        var bottom = vertical.Upper * width;
        var chroma = new TiffLumaChromaRows(
            raster.ChromaBlue.Slice(top, width),
            raster.ChromaBlue.Slice(bottom, width),
            raster.ChromaRed.Slice(top, width),
            raster.ChromaRed.Slice(bottom, width),
            vertical.Weight);
        var rowBytes = raster.Size.Width * ImageSize.PixelBytes;
        var pixels = raster.Pixels.Slice(row * rowBytes, rowBytes);
        var processed = 0;
        if (Vector128.IsHardwareAccelerated && horizontal.Shift == HalfSamplingShift)
        {
            var first = horizontal.Origin;
            if (first != 0)
            {
                ConvertScalarPixels(pixels[..ImageSize.PixelBytes], chroma, 0, horizontal, matrix);
            }

            processed = first + TiffLumaChromaHorizontalDouble.Convert(pixels[(first * ImageSize.PixelBytes)..], chroma, first != 0, matrix);
        }

        ConvertScalarPixels(pixels[(processed * ImageSize.PixelBytes)..], chroma, processed, horizontal, matrix);
    }

    /// <summary>Converts the row edges or an entire row with general chroma spacing.</summary>
    /// <param name="pixels">The luma staging pixels to convert in place.</param>
    /// <param name="chroma">The adjacent chroma rows.</param>
    /// <param name="column">The first pixel coordinate in the page.</param>
    /// <param name="horizontal">The horizontal sample position mapping.</param>
    /// <param name="matrix">The page color transform.</param>
    private static void ConvertScalarPixels(Span<byte> pixels, scoped TiffLumaChromaRows chroma, int column, in Axis horizontal, in TiffLumaChromaMatrix matrix)
    {
        var previous = -1;
        var chromaBlue = default(ChromaRange);
        var chromaRed = default(ChromaRange);
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var (lower, upper, weight) = horizontal.At(column);
            if (lower != previous)
            {
                // Several luma samples can share these two already interpolated chroma columns.
                chromaBlue = ChromaRange.Create(chroma.TopBlue, chroma.BottomBlue, lower, upper, chroma.Weight);
                chromaRed = ChromaRange.Create(chroma.TopRed, chroma.BottomRed, lower, upper, chroma.Weight);
                previous = lower;
            }

            var pixel = pixels[offset..];
            TiffLumaChromaMatrix.Write(matrix, pixel[0], chromaBlue.First + (chromaBlue.Delta * weight), chromaRed.First + (chromaRed.Delta * weight), pixel);
            column++;
        }
    }

    /// <summary>The chroma positions along a TIFF sampling axis, measured in half-pixel units.</summary>
    /// <param name="Origin">The first chroma center relative to the luma origin.</param>
    /// <param name="Shift">The shift to convert half-pixel positions to sample indices.</param>
    /// <param name="Mask">The fractional-position bits.</param>
    /// <param name="Reciprocal">The inverse spacing.</param>
    /// <param name="Last">The last available sample index.</param>
    private readonly record struct Axis(int Origin, int Shift, int Mask, float Reciprocal, int Last)
    {
        /// <summary>Prepares an axis with the phase specified in Section 21.</summary>
        /// <param name="spacing">The number of luma samples per chroma sample.</param>
        /// <param name="count">The number of stored chroma samples along the axis.</param>
        /// <param name="centered">Whether the origin is halfway across a sampling unit.</param>
        /// <returns>The fixed-point coordinate mapping.</returns>
        internal static Axis Create(int spacing, int count, bool centered)
        {
            var doubled = spacing << 1;
            return new(centered ? spacing - 1 : 0, BitOperations.TrailingZeroCount(doubled), doubled - 1, 1F / doubled, count - 1);
        }

        /// <summary>Maps a luma pixel to two adjacent samples, replicating chroma at the page edge.</summary>
        /// <param name="coordinate">The luma coordinate.</param>
        /// <returns>The enclosing pair of chroma samples and interpolation weight.</returns>
        internal Position At(int coordinate)
        {
            var position = Math.Max(0, (coordinate << 1) - Origin);
            var lower = Math.Min(position >> Shift, Last);
            return new(lower, Math.Min(lower + 1, Last), (position & Mask) * Reciprocal);
        }
    }

    /// <summary>A pair of source samples and the fraction between them.</summary>
    /// <param name="Lower">The earlier sample index.</param>
    /// <param name="Upper">The later sample index.</param>
    /// <param name="Weight">The fraction assigned to the later sample.</param>
    private readonly record struct Position(int Lower, int Upper, float Weight);

    /// <summary>Two vertically interpolated centers shared by consecutive luma positions.</summary>
    /// <param name="First">The value at the left center.</param>
    /// <param name="Delta">The difference between the right and left centers.</param>
    private readonly record struct ChromaRange(float First, float Delta)
    {
        /// <summary>Interpolates two columns without rounding before color conversion.</summary>
        /// <param name="top">The first chroma row.</param>
        /// <param name="bottom">The second chroma row.</param>
        /// <param name="left">The first chroma column.</param>
        /// <param name="right">The second chroma column.</param>
        /// <param name="weight">The fraction of the second row.</param>
        /// <returns>The shared values for one horizontal interval.</returns>
        internal static ChromaRange Create(ReadOnlySpan<byte> top, ReadOnlySpan<byte> bottom, int left, int right, float weight)
        {
            var first = top[left] + ((bottom[left] - top[left]) * weight);
            var last = top[right] + ((bottom[right] - top[right]) * weight);
            return new(first, last - first);
        }
    }
}
