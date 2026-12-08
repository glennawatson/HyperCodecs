// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.JpegXr;

/// <summary>Converts visible block averages to unscaled JPEG XR average coefficients.</summary>
internal static class JpegXrEncoderSamples
{
    /// <summary>The width and height of a complete macroblock.</summary>
    private const int Edge = JpegXrWindow.MacroblockEdge;

    /// <summary>The midpoint bias subtracted from unsigned 8-bit RGB.</summary>
    private const int SampleBias = 128;

    /// <summary>The byte index of blue within a packed RGBA pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The green shift in a little-endian packed word.</summary>
    private const int GreenShift = 8;

    /// <summary>The blue shift in a little-endian packed word.</summary>
    private const int BlueShift = 16;

    /// <summary>The scale of two four-by-four inverse transforms for an exactly flat macroblock.</summary>
    private const int AverageScale = 16;

    /// <summary>Rounds the visible RGB average and converts it to a flat macroblock's three average coefficients.</summary>
    /// <param name="pixels">All packed RGBA8 pixels in the source raster.</param>
    /// <param name="size">The source dimensions before crop padding.</param>
    /// <param name="column">The macroblock column within the tile.</param>
    /// <param name="row">The macroblock row within the tile.</param>
    /// <param name="cancellationToken">Cancels before averaging the macroblock.</param>
    /// <returns>Unscaled average values; both chroma planes have full sampling.</returns>
    internal static JpegXrCoefficients Read(ReadOnlySpan<byte> pixels, ImageSize size, int column, int row, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var left = column * Edge;
        var top = row * Edge;
        var rectangle = new SampleBlock(size.Width, left, top, Math.Min(Edge, size.Width - left), Math.Min(Edge, size.Height - top));
        var totals = Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian && rectangle.Width >= Vector128<uint>.Count
            ? SumVectors(MemoryMarshal.Cast<byte, uint>(pixels), rectangle)
            : SumScalar(pixels, rectangle);
        return ConvertToAverage(totals, rectangle.Width * rectangle.Height);
    }

    /// <summary>Sums each color channel, ignoring alpha and any unrepresented edge padding.</summary>
    /// <param name="pixels">The packed RGBA8 source raster.</param>
    /// <param name="block">The visible rectangle of one macroblock.</param>
    /// <returns>The three independent sums.</returns>
    private static RedGreenBlueTotals SumScalar(ReadOnlySpan<byte> pixels, SampleBlock block)
    {
        var red = 0;
        var green = 0;
        var blue = 0;
        for (var row = 0; row < block.Height; row++)
        {
            var start = (((block.Top + row) * block.Stride) + block.Left) * ImageSize.PixelBytes;
            var samples = pixels.Slice(start, block.Width * ImageSize.PixelBytes);
            for (var offset = 0; offset < samples.Length; offset += ImageSize.PixelBytes)
            {
                red += samples[offset];
                green += samples[offset + 1];
                blue += samples[offset + BlueOffset];
            }
        }

        return new(red, green, blue);
    }

    /// <summary>Sums RGBA channels from full SIMD groups, then adds any scalar tail on a cropped block.</summary>
    /// <param name="pixels">The source reinterpreted as little-endian packed pixels.</param>
    /// <param name="block">The visible rectangle of one macroblock.</param>
    /// <returns>The three independent sums.</returns>
    private static RedGreenBlueTotals SumVectors(ReadOnlySpan<uint> pixels, SampleBlock block)
    {
        var red = Vector128<uint>.Zero;
        var green = Vector128<uint>.Zero;
        var blue = Vector128<uint>.Zero;
        var mask = Vector128.Create((uint)byte.MaxValue);
        var lanes = Vector128<uint>.Count;
        var width = block.Width - (block.Width % lanes);
        for (var row = 0; row < block.Height; row++)
        {
            var start = ((block.Top + row) * block.Stride) + block.Left;
            var samples = pixels.Slice(start, width);
            for (var offset = 0; offset < samples.Length; offset += lanes)
            {
                var packed = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(samples), (nuint)offset);
                red += packed & mask;
                green += (packed >> GreenShift) & mask;
                blue += (packed >> BlueShift) & mask;
            }
        }

        var totals = new RedGreenBlueTotals((int)Vector128.Sum(red), (int)Vector128.Sum(green), (int)Vector128.Sum(blue));
        if (width == block.Width)
        {
            return totals;
        }

        var tail = block with { Left = block.Left + width, Width = block.Width - width };
        var extra = SumScalar(MemoryMarshal.AsBytes(pixels), tail);
        return new(totals.Red + extra.Red, totals.Green + extra.Green, totals.Blue + extra.Blue);
    }

    /// <summary>Applies the reversible RGB to YUV lifting from T.832 Table D.6 to rounded average samples.</summary>
    /// <param name="sums">The channel sums over the visible block.</param>
    /// <param name="count">The number of visible samples in the block.</param>
    /// <returns>The signed coefficients that reconstruct the rounded RGB averages.</returns>
    private static JpegXrCoefficients ConvertToAverage(RedGreenBlueTotals sums, int count)
    {
        var half = count >> 1;
        var red = (sums.Red + half) / count;
        var green = (sums.Green + half) / count;
        var blueDifference = ((sums.Blue + half) / count) - red;
        var greenDifference = red - green + ((blueDifference + 1) >> 1);
        return new((green + (greenDifference >> 1) - SampleBias) * AverageScale, -greenDifference * AverageScale, blueDifference * AverageScale);
    }

    /// <summary>Identifies a block's visible rectangle within the original raster.</summary>
    /// <param name="Stride">The source row width in pixels.</param>
    /// <param name="Left">The column of the first visible pixel.</param>
    /// <param name="Top">The row of the first visible pixel.</param>
    /// <param name="Width">The number of visible columns.</param>
    /// <param name="Height">The number of visible rows.</param>
    private readonly record struct SampleBlock(int Stride, int Left, int Top, int Width, int Height);

    /// <summary>The summed channels of a visible block.</summary>
    /// <param name="Red">The sum of the red samples.</param>
    /// <param name="Green">The sum of the green samples.</param>
    /// <param name="Blue">The sum of the blue samples.</param>
    private readonly record struct RedGreenBlueTotals(int Red, int Green, int Blue);
}
