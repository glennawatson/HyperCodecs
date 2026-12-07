// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;
using static HyperCodecs.Images.Ycc601Weights;

namespace HyperCodecs.Images.Tiff;

/// <summary>Converts top-down RGBA into the interleaved units of TIFF 6.0 Section 21.</summary>
internal static class TiffYCbCrEncoderRows
{
    /// <summary>The neutral code of both full-range chroma components.</summary>
    private const int ChromaCenter = 128;

    /// <summary>The offset of blue in a straight RGBA pixel.</summary>
    private const int BlueChannel = 2;

    /// <summary>The mask controlling cancellation checks within a sampling-unit row.</summary>
    private const int CancellationMask = 0x3FF;

    /// <summary>Writes one complete strip of sampling units, averaging chroma at the centered position.</summary>
    /// <param name="pixels">The RGBA strip, without padding.</param>
    /// <param name="layout">The width and chroma sampling.</param>
    /// <param name="output">The exact number of coded bytes in the strip.</param>
    /// <param name="cancellationToken">Cancels between groups of input pixels.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, in Tiff8BitSegmentLayout layout, Span<byte> output, CancellationToken cancellationToken)
    {
        var stride = layout.Size.Width * ImageSize.PixelBytes;
        var sampling = layout.Sampling;
        var unitBytes = (sampling.Width * sampling.Height) + TiffYCbCrSegmentSize.ChromaComponents;
        var bandBytes = stride * sampling.Height;
        var vectorize = Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteBand(pixels[..bandBytes], output[..layout.UnitRowBytes], new(stride, sampling, unitBytes, vectorize), cancellationToken);
            pixels = pixels[bandBytes..];
            output = output[layout.UnitRowBytes..];
        }
    }

    /// <summary>Applies the blue and red chroma weights to a centered box-filtered unit.</summary>
    /// <param name="output">The two stored chroma bytes.</param>
    /// <param name="red">The sum of red over the sampling unit.</param>
    /// <param name="green">The sum of green over the sampling unit.</param>
    /// <param name="blue">The sum of blue over the sampling unit.</param>
    /// <param name="logPixels">The base-two logarithm of the unit's luma count.</param>
    internal static void StoreChroma(Span<byte> output, int red, int green, int blue, int logPixels)
    {
        var shift = WeightBits + logPixels;
        var bias = (Round << logPixels) + (ChromaCenter << shift);
        var cb = ((red * CbRed) + (green * CbGreen) + (blue * PositiveChromaWeight) + bias) >> shift;
        var cr = ((red * PositiveChromaWeight) + (green * CrGreen) + (blue * CrBlue) + bias) >> shift;
        output[0] = (byte)Math.Min(cb, byte.MaxValue);
        output[1] = (byte)Math.Min(cr, byte.MaxValue);
    }

    /// <summary>Writes left-to-right units for one band of luma rows.</summary>
    /// <param name="pixels">The packed RGBA band.</param>
    /// <param name="output">The band of output units.</param>
    /// <param name="band">The unit geometry.</param>
    /// <param name="cancellationToken">Cancels unusually wide bands.</param>
    private static void WriteBand(ReadOnlySpan<byte> pixels, Span<byte> output, Band band, CancellationToken cancellationToken)
    {
        var (stride, sampling, unitBytes, vectorize) = band;
        if (vectorize && sampling.Width == 1)
        {
            var count = TiffYCbCrEncoderVectors.WriteFull(pixels, output, cancellationToken);
            pixels = pixels[(count * ImageSize.PixelBytes)..];
            output = output[(count * unitBytes)..];
            stride = pixels.Length;
            vectorize = false;
        }

        const int Half = 2;
        var offset = vectorize && sampling == new ImageSize(Half, Half)
            ? TiffYCbCrEncoderVectors.WriteHalfBoth(pixels, stride, output, cancellationToken)
            : 0;
        output = output[((offset / (sampling.Width * ImageSize.PixelBytes)) * unitBytes)..];
        var step = sampling.Width * ImageSize.PixelBytes;
        var logPixels = BitOperations.Log2((uint)(sampling.Width * sampling.Height));
        for (; offset < stride; offset += step)
        {
            if ((offset & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var unit = output[..unitBytes];
            if (vectorize)
            {
                TiffYCbCrEncoderVectors.WriteSampledUnit(pixels[offset..], stride, sampling, logPixels, unit);
            }
            else
            {
                WriteScalarUnit(pixels[offset..], stride, sampling, logPixels, unit);
            }

            output = output[unitBytes..];
        }
    }

    /// <summary>Computes luma per pixel and chroma from the unrounded unit totals.</summary>
    /// <param name="pixels">RGBA starting at the unit's first pixel.</param>
    /// <param name="stride">The packed raster's luma row stride.</param>
    /// <param name="sampling">The visible dimensions of the unit.</param>
    /// <param name="logPixels">The power-of-two averaging shift.</param>
    /// <param name="output">The encoded sample unit.</param>
    private static void WriteScalarUnit(ReadOnlySpan<byte> pixels, int stride, ImageSize sampling, int logPixels, Span<byte> output)
    {
        var red = 0;
        var green = 0;
        var blue = 0;
        var position = 0;
        for (var y = 0; y < sampling.Height; y++)
        {
            for (var x = 0; x < sampling.Width; x++)
            {
                var offset = (y * stride) + (x * ImageSize.PixelBytes);
                var r = pixels[offset];
                var g = pixels[offset + 1];
                var b = pixels[offset + BlueChannel];
                output[position] = (byte)(((r * LumaRed) + (g * LumaGreen) + (b * LumaBlue) + Round) >> WeightBits);
                position++;
                red += r;
                green += g;
                blue += b;
            }
        }

        StoreChroma(output[position..], red, green, blue, logPixels);
    }

    /// <summary>The dimensions of a band of sampling units.</summary>
    /// <param name="Stride">The source RGBA row size in bytes.</param>
    /// <param name="Sampling">The size of one unit.</param>
    /// <param name="UnitBytes">The encoded unit's sample count.</param>
    /// <param name="Vectorize">Whether to use the packed SIMD routines.</param>
    private readonly record struct Band(int Stride, ImageSize Sampling, int UnitBytes, bool Vectorize);
}
