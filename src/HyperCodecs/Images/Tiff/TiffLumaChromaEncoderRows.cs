// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;
using static HyperCodecs.Images.LumaChroma601Weights;

namespace HyperCodecs.Images.Tiff;

/// <summary>Converts top-down red-green-blue-alpha into the interleaved units of TIFF 6.0 Section 21.</summary>
internal static class TiffLumaChromaEncoderRows
{
    /// <summary>The neutral code of both full-range chroma components.</summary>
    private const int ChromaCenter = 128;

    /// <summary>The offset of blue in a straight red-green-blue-alpha pixel.</summary>
    private const int BlueChannel = 2;

    /// <summary>The mask controlling cancellation checks within a sampling-unit row.</summary>
    private const int CancellationMask = 0x3FF;

    /// <summary>Writes one complete strip of sampling units, averaging chroma at the centered position.</summary>
    /// <param name="pixels">The red-green-blue-alpha strip, without padding.</param>
    /// <param name="layout">The width and chroma sampling.</param>
    /// <param name="output">The exact number of coded bytes in the strip.</param>
    /// <param name="cancellationToken">Cancels between groups of input pixels.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, in Tiff8BitSegmentLayout layout, Span<byte> output, CancellationToken cancellationToken)
    {
        var stride = layout.Size.Width * ImageSize.PixelBytes;
        var sampling = layout.Sampling;
        var unitBytes = (sampling.Width * sampling.Height) + TiffLumaChromaSegmentSize.ChromaComponents;
        var bandBytes = stride * sampling.Height;
        var vectorize = Vector128.IsHardwareAccelerated;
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
    /// <param name="pixelCountLogarithm">The base-two logarithm of the unit's luma count.</param>
    internal static void StoreChroma(Span<byte> output, int red, int green, int blue, int pixelCountLogarithm)
    {
        var shift = WeightBits + pixelCountLogarithm;
        var bias = (Round << pixelCountLogarithm) + (ChromaCenter << shift);
        var chromaBlue = ((red * BlueDifferenceRed) + (green * BlueDifferenceGreen) + (blue * PositiveChromaWeight) + bias) >> shift;
        var chromaRed = ((red * PositiveChromaWeight) + (green * RedDifferenceGreen) + (blue * RedDifferenceBlue) + bias) >> shift;
        output[0] = (byte)Math.Min(chromaBlue, byte.MaxValue);
        output[1] = (byte)Math.Min(chromaRed, byte.MaxValue);
    }

    /// <summary>Writes left-to-right units for one band of luma rows.</summary>
    /// <param name="pixels">The packed red-green-blue-alpha band.</param>
    /// <param name="output">The band of output units.</param>
    /// <param name="band">The unit geometry.</param>
    /// <param name="cancellationToken">Cancels unusually wide bands.</param>
    private static void WriteBand(ReadOnlySpan<byte> pixels, Span<byte> output, Band band, CancellationToken cancellationToken)
    {
        var (stride, sampling, unitBytes, vectorize) = band;
        if (sampling.Width == 1 && Vector128.IsHardwareAccelerated)
        {
            var count = TiffLumaChromaEncoderVectors.WriteFull(pixels, output, cancellationToken);
            pixels = pixels[(count * ImageSize.PixelBytes)..];
            output = output[(count * unitBytes)..];
            stride = pixels.Length;
            vectorize = false;
        }

        const int Half = 2;
        var offset = vectorize && sampling == new ImageSize(Half, Half)
            ? TiffLumaChromaEncoderVectors.WriteHalfBoth(pixels, stride, output, cancellationToken)
            : 0;
        output = output[((offset / (sampling.Width * ImageSize.PixelBytes)) * unitBytes)..];
        var step = sampling.Width * ImageSize.PixelBytes;
        var pixelCountLogarithm = BitOperations.Log2((uint)(sampling.Width * sampling.Height));
        for (; offset < stride; offset += step)
        {
            if ((offset & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var unit = output[..unitBytes];
            if (vectorize)
            {
                TiffLumaChromaEncoderVectors.WriteSampledUnit(pixels[offset..], stride, sampling, pixelCountLogarithm, unit);
            }
            else
            {
                WriteScalarUnit(pixels[offset..], stride, sampling, pixelCountLogarithm, unit);
            }

            output = output[unitBytes..];
        }
    }

    /// <summary>Computes luma per pixel and chroma from the unrounded unit totals.</summary>
    /// <param name="pixels">Red-green-blue-alpha starting at the unit's first pixel.</param>
    /// <param name="stride">The packed raster's luma row stride.</param>
    /// <param name="sampling">The visible dimensions of the unit.</param>
    /// <param name="pixelCountLogarithm">The power-of-two averaging shift.</param>
    /// <param name="output">The encoded sample unit.</param>
    private static void WriteScalarUnit(ReadOnlySpan<byte> pixels, int stride, ImageSize sampling, int pixelCountLogarithm, Span<byte> output)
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
                var redSample = pixels[offset];
                var greenSample = pixels[offset + 1];
                var blueSample = pixels[offset + BlueChannel];
                output[position] = (byte)(((redSample * LumaRed) + (greenSample * LumaGreen) + (blueSample * LumaBlue) + Round) >> WeightBits);
                position++;
                red += redSample;
                green += greenSample;
                blue += blueSample;
            }
        }

        StoreChroma(output[position..], red, green, blue, pixelCountLogarithm);
    }

    /// <summary>The dimensions of a band of sampling units.</summary>
    /// <param name="Stride">The source red-green-blue-alpha row size in bytes.</param>
    /// <param name="Sampling">The size of one unit.</param>
    /// <param name="UnitBytes">The encoded unit's sample count.</param>
    /// <param name="Vectorize">Whether to use the packed SIMD routines.</param>
    private readonly record struct Band(int Stride, ImageSize Sampling, int UnitBytes, bool Vectorize);
}
