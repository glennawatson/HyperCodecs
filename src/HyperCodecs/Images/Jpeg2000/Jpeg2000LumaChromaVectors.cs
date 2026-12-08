// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Converts consecutive or pair-aligned YCC samples in four-pixel groups.</summary>
internal static class Jpeg2000LumaChromaVectors
{
    /// <summary>Writes the full SIMD groups of a direct full-resolution row.</summary>
    /// <param name="source">The native sample rows.</param>
    /// <param name="ranges">The native ranges and midpoints.</param>
    /// <param name="matrix">The inverse YCC matrix.</param>
    /// <param name="destination">The packed RGB row.</param>
    /// <param name="stride">The number of packed bytes per pixel.</param>
    /// <param name="premultiplied">Whether to recover unassociated native codes.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The column at which to resume with scalar conversion.</returns>
    internal static int Write(
        scoped in Jpeg2000LumaChromaRowsSources source,
        in Jpeg2000LumaChromaRowsRanges ranges,
        in Jpeg2000LumaChromaMatrix matrix,
        Span<byte> destination,
        int stride,
        bool premultiplied,
        CancellationToken token)
    {
        var width = destination.Length / stride;
        if (!Vector128.IsHardwareAccelerated || width < Vector128<int>.Count)
        {
            return 0;
        }

        if (!CanRead(source, width, premultiplied))
        {
            return 0;
        }

        var x = 0;
        for (; x <= width - Vector128<int>.Count; x += Vector128<int>.Count)
        {
            Jpeg2000RowWriter.CheckCancellation(x, token);
            var redGreenBlueUnused = premultiplied ? ReadAssociated(source, ranges, matrix, x) : ReadStraight(source, ranges, matrix, x);
            var pixels = destination[(x * stride)..];
            if (stride == ImageSize.PixelBytes)
            {
                redGreenBlueUnused.CopyTo(pixels);
            }
            else
            {
                PackedRedGreenBlueSamples.WriteBlock(redGreenBlueUnused, pixels);
            }
        }

        return x;
    }

    /// <summary>Checks all required channel grids before writing a vector group.</summary>
    /// <param name="source">The complete routed row.</param>
    /// <param name="width">The requested output width.</param>
    /// <param name="premultiplied">Whether native opacity is required to recover the colours.</param>
    /// <returns>Whether every required plane supplies consecutive or aligned pair samples.</returns>
    private static bool CanRead(scoped in Jpeg2000LumaChromaRowsSources source, int width, bool premultiplied) =>
        CanRead(source.Luma, width) && CanRead(source.BlueChroma, width) && CanRead(source.RedChroma, width) && (!premultiplied || CanRead(source.Alpha, width));

    /// <summary>Checks whether the original packed samples can be loaded without routing or interpolation.</summary>
    /// <param name="channel">The selected logical channel.</param>
    /// <param name="width">The requested row width.</param>
    /// <returns>Whether the channel supplies consecutive native integer samples.</returns>
    private static bool CanRead(Jpeg2000RowChannel channel, int width) => channel.Palette.IsEmpty && (channel.IsContiguous(width) || channel.IsAlignedPair(width));

    /// <summary>Converts a group of native unassociated pixels without per-pixel grid division.</summary>
    /// <param name="source">The three original sample rows.</param>
    /// <param name="ranges">The original ranges and chroma midpoints.</param>
    /// <param name="matrix">The inverse colour matrix.</param>
    /// <param name="x">The first column of the group.</param>
    /// <returns>Four RGBX pixels.</returns>
    private static Vector128<byte> ReadStraight(scoped in Jpeg2000LumaChromaRowsSources source, in Jpeg2000LumaChromaRowsRanges ranges, in Jpeg2000LumaChromaMatrix matrix, int x)
    {
        var y = Normalize(ReadCodes(source.Luma, x, (int)ranges.Luma.Maximum), ranges.Luma);
        var chromaBlue = Normalize(ReadCodes(source.BlueChroma, x, (int)ranges.BlueChroma.Maximum), ranges.BlueChroma);
        var chromaRed = Normalize(ReadCodes(source.RedChroma, x, (int)ranges.RedChroma.Maximum), ranges.RedChroma);
        return ConvertBlock(y, chromaBlue, chromaRed, matrix);
    }

    /// <summary>Shares one vector of inverse opacity across the three associated colour planes.</summary>
    /// <param name="source">The colour and opacity sample rows.</param>
    /// <param name="ranges">The original colour ranges and chroma midpoints.</param>
    /// <param name="matrix">The inverse colour matrix.</param>
    /// <param name="x">The first column of the group.</param>
    /// <returns>Four straight RGBX pixels, with black output at zero opacity.</returns>
    private static Vector128<byte> ReadAssociated(scoped in Jpeg2000LumaChromaRowsSources source, in Jpeg2000LumaChromaRowsRanges ranges, in Jpeg2000LumaChromaMatrix matrix, int x)
    {
        var maximum = (int)source.Alpha.Maximum;
        var alpha = ReadCodes(source.Alpha, x, maximum);
        var factor = Vector128.Create((float)maximum) / Vector128.ConvertToSingle(Vector128.Max(alpha, Vector128.Create(1)));
        var visible = Vector128.GreaterThan(alpha, Vector128<int>.Zero).AsSingle();
        var y = Recover(ReadCodes(source.Luma, x, (int)ranges.Luma.Maximum), ranges.Luma, factor) & visible;
        var chromaBlue = Recover(ReadCodes(source.BlueChroma, x, (int)ranges.BlueChroma.Maximum), ranges.BlueChroma, factor) & visible;
        var chromaRed = Recover(ReadCodes(source.RedChroma, x, (int)ranges.RedChroma.Maximum), ranges.RedChroma, factor) & visible;
        return ConvertBlock(y, chromaBlue, chromaRed, matrix);
    }

    /// <summary>Clips and centres a group of unsigned codes without reducing their precision.</summary>
    /// <param name="codes">The clipped native codes.</param>
    /// <param name="range">The original code range.</param>
    /// <returns>Four luma or chroma values in display byte units.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Normalize(Vector128<int> codes, Jpeg2000LumaChromaRowsRange range) =>
        Vector128.ConvertToSingle(codes - Vector128.Create((int)range.Center)) * Vector128.Create(range.Scale);

    /// <summary>Removes associated opacity before centring the native samples.</summary>
    /// <param name="codes">The clipped associated codes.</param>
    /// <param name="range">The original code range.</param>
    /// <param name="factor">The inverse opacity for each pixel.</param>
    /// <returns>Four unassociated luma or chroma values in display byte units.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Recover(Vector128<int> codes, Jpeg2000LumaChromaRowsRange range, Vector128<float> factor)
    {
        var scaled = Vector128.Min(Vector128.ConvertToSingle(codes) * factor, Vector128.Create((float)range.Maximum));
        return (scaled - Vector128.Create((float)range.Center)) * Vector128.Create(range.Scale);
    }

    /// <summary>Loads four consecutive or two pair-aligned codes and clips them to their unsigned range.</summary>
    /// <param name="channel">The source and its verified spacing.</param>
    /// <param name="x">The first column of a complete vector group.</param>
    /// <param name="maximum">The original upper code bound.</param>
    /// <returns>Four native codes in output order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> ReadCodes(Jpeg2000RowChannel channel, int x, int maximum)
    {
        var samples = channel.Samples;
        var codes = channel.IsUnitSpacing ? Vector128.LoadUnsafe(ref Unsafe.AsRef(in samples[x])) : DuplicatePair(ref Unsafe.AsRef(in samples[x >> 1]));
        return Vector128.Clamp(codes, Vector128<int>.Zero, Vector128.Create(maximum));
    }

    /// <summary>Expands two subsampled codes to four pixels on a pair-aligned grid.</summary>
    /// <param name="first">The first of two consecutive native codes.</param>
    /// <returns>Each input code duplicated into two adjacent 32-bit lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> DuplicatePair(ref int first)
    {
        var pair = Vector128.Create(Vector64.LoadUnsafe(ref first), Vector64<int>.Zero).AsByte();
        return VectorZip.LowerDoubleWords(pair, pair).AsInt32();
    }

    /// <summary>Applies the inverse matrix and interleaves the four RGB results with padding.</summary>
    /// <param name="y">Four luma values.</param>
    /// <param name="chromaBlue">Four centred blue chroma values.</param>
    /// <param name="chromaRed">Four centred red chroma values.</param>
    /// <param name="matrix">The inverse YCC matrix.</param>
    /// <returns>Four packed RGB pixels with a temporary fourth byte.</returns>
    private static Vector128<byte> ConvertBlock(Vector128<float> y, Vector128<float> chromaBlue, Vector128<float> chromaRed, in Jpeg2000LumaChromaMatrix matrix)
    {
        var red = Quantize(y + ((chromaBlue * Vector128.Create(matrix.RedFromChromaBlue)) + (chromaRed * Vector128.Create(matrix.RedFromChromaRed))));
        var green = Quantize(y + ((chromaBlue * Vector128.Create(matrix.GreenFromChromaBlue)) + (chromaRed * Vector128.Create(matrix.GreenFromChromaRed))));
        var blue = Quantize(y + ((chromaBlue * Vector128.Create(matrix.BlueFromChromaBlue)) + (chromaRed * Vector128.Create(matrix.BlueFromChromaRed))));
        return VectorZip.LowerWords(VectorZip.LowerBytes(red, green), VectorZip.LowerBytes(blue, Vector128.Create(byte.MaxValue)));
    }

    /// <summary>Rounds four display samples and puts them in the low four bytes.</summary>
    /// <param name="samples">The nonlinear RGB values in display byte units.</param>
    /// <returns>The four clipped bytes, followed by padding.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Quantize(Vector128<float> samples)
    {
        var clipped = Vector128.Clamp(samples + Vector128.Create(Jpeg2000LumaChromaRows.Half), Vector128<float>.Zero, Vector128.Create((float)byte.MaxValue));
        var rounded = Vector128.ConvertToInt32Native(clipped).AsUInt32();
        return Vector128.Narrow(Vector128.Narrow(rounded, Vector128<uint>.Zero), Vector128<ushort>.Zero);
    }
}
