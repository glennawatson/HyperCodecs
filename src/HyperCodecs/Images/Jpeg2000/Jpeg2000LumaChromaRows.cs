// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Converts native sYCC and e-sYCC code values to clipped display RGB without an intermediate raster.</summary>
internal static class Jpeg2000LumaChromaRows
{
    /// <summary>The offset used to round nonnegative display codes to the nearest integer.</summary>
    internal const float Half = 0.5F;

    /// <summary>The blue byte offset in an RGB pixel.</summary>
    private const int Blue = PackedRedGreenBlueSamples.PixelBytes - 1;

    /// <summary>Converts logical code values through their native ranges and the selected inverse matrix.</summary>
    /// <param name="source">The three logical colour rows and optional associated opacity.</param>
    /// <param name="colorSpace">The selected colour declaration.</param>
    /// <param name="destination">The exact packed RGB row.</param>
    /// <param name="stride">The number of bytes per pixel, with optional opacity.</param>
    /// <param name="premultiplied">Whether to undo associated opacity in the original sample space.</param>
    /// <param name="token">Cancels copying.</param>
    /// <exception cref="InvalidDataException">A YCC channel or its associated opacity has signed samples.</exception>
    internal static void Write(scoped in Jpeg2000LumaChromaRowsSources source, Jpeg2000ColorSpace colorSpace, Span<byte> destination, int stride, bool premultiplied, CancellationToken token)
    {
        if (source.Luma.Bias != 0 || source.BlueChroma.Bias != 0 || source.RedChroma.Bias != 0 || source.Alpha.Bias != 0)
        {
            throw new InvalidDataException("JPEG 2000 sYCC, e-sYCC and opacity samples must use unsigned codes.");
        }

        var matrix = Jpeg2000LumaChromaMatrix.Select(colorSpace, Math.Max(source.Luma.Maximum, Math.Max(source.BlueChroma.Maximum, source.RedChroma.Maximum)));
        var ranges = new Jpeg2000LumaChromaRowsRanges(
            Jpeg2000LumaChromaRowsRange.Create(source.Luma, false),
            Jpeg2000LumaChromaRowsRange.Create(source.BlueChroma, true),
            Jpeg2000LumaChromaRowsRange.Create(source.RedChroma, true));
        var x = Jpeg2000LumaChromaVectors.Write(source, ranges, matrix, destination, stride, premultiplied, token);
        WriteTail(source, ranges, matrix, destination[(x * stride)..], x, new(stride, premultiplied), token);
    }

    /// <summary>Converts a resampled, indexed, alpha-associated or trailing row segment one pixel at a time.</summary>
    /// <param name="source">The routed native samples.</param>
    /// <param name="ranges">The luma and chroma scaling terms.</param>
    /// <param name="matrix">The inverse YCC matrix.</param>
    /// <param name="destination">The packed output starting at the first unwritten pixel.</param>
    /// <param name="x">The first column not already written.</param>
    /// <param name="output">The output stride and whether to undo associated opacity.</param>
    /// <param name="token">Cancels copying.</param>
    private static void WriteTail(
        scoped in Jpeg2000LumaChromaRowsSources source,
        in Jpeg2000LumaChromaRowsRanges ranges,
        in Jpeg2000LumaChromaMatrix matrix,
        Span<byte> destination,
        int x,
        Output output,
        CancellationToken token)
    {
        while (!destination.IsEmpty)
        {
            Jpeg2000RowWriter.CheckCancellation(x, token);
            WritePixel(source, ranges, matrix, destination, x, output.Premultiplied);
            if (output.Stride == ImageSize.PixelBytes)
            {
                destination[PackedRedGreenBlueSamples.PixelBytes] = byte.MaxValue;
            }

            destination = destination[output.Stride..];
            x++;
        }
    }

    /// <summary>Converts one pixel, using black for fully transparent associated colour.</summary>
    /// <param name="source">The routed native samples.</param>
    /// <param name="ranges">The luma and chroma scaling terms.</param>
    /// <param name="matrix">The inverse YCC matrix.</param>
    /// <param name="pixel">The output starting at this pixel's first colour byte.</param>
    /// <param name="x">The reference column.</param>
    /// <param name="premultiplied">Whether to remove associated opacity.</param>
    private static void WritePixel(
        scoped in Jpeg2000LumaChromaRowsSources source,
        in Jpeg2000LumaChromaRowsRanges ranges,
        in Jpeg2000LumaChromaMatrix matrix,
        Span<byte> pixel,
        int x,
        bool premultiplied)
    {
        var alpha = premultiplied ? source.Alpha.Magnitude(x) : 1;
        if (alpha == 0)
        {
            pixel[..PackedRedGreenBlueSamples.PixelBytes].Clear();
            return;
        }

        // T.800 I.5.3.6 equation I-5 operates on the stored code, before chroma centering.
        var unassociate = premultiplied ? source.Alpha.Maximum / (float)alpha : 1F;
        var y = ranges.Luma.Normalize(source.Luma.Magnitude(x), unassociate);
        var chromaBlue = ranges.BlueChroma.Normalize(source.BlueChroma.Magnitude(x), unassociate);
        var chromaRed = ranges.RedChroma.Normalize(source.RedChroma.Magnitude(x), unassociate);
        pixel[0] = Quantize(y + ((chromaBlue * matrix.RedFromChromaBlue) + (chromaRed * matrix.RedFromChromaRed)));
        pixel[1] = Quantize(y + ((chromaBlue * matrix.GreenFromChromaBlue) + (chromaRed * matrix.GreenFromChromaRed)));
        pixel[Blue] = Quantize(y + ((chromaBlue * matrix.BlueFromChromaBlue) + (chromaRed * matrix.BlueFromChromaRed)));
    }

    /// <summary>Rounds and clips the nonlinear display code to one byte.</summary>
    /// <param name="sample">The sRGB sample measured in byte units.</param>
    /// <returns>The nearest byte, with ties rounded up.</returns>
    private static byte Quantize(float sample) => (byte)Math.Clamp(sample + Half, 0F, byte.MaxValue);

    /// <summary>Specifies the packed output and how to treat source opacity.</summary>
    /// <param name="Stride">The number of output bytes per pixel.</param>
    /// <param name="Premultiplied">Whether source opacity is associated.</param>
    private readonly record struct Output(int Stride, bool Premultiplied);
}
