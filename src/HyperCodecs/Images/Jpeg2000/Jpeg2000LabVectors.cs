// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Converts groups of consecutive native CIELab samples without scalar grid lookup.</summary>
internal static class Jpeg2000LabVectors
{
    /// <summary>The blue lane in the packed linear RGB matrix.</summary>
    private const int Blue = PackedRedGreenBlueSamples.PixelBytes - 1;

    /// <summary>The index of the final pixel in a four-pixel group.</summary>
    private const int LastPixel = 3;

    /// <summary>Projects a contiguous group of four native pixels per iteration.</summary>
    /// <param name="source">The mapped colour and alpha planes.</param>
    /// <param name="ranges">The integer-to-Lab mappings.</param>
    /// <param name="projection">The adapted transform to linear sRGB.</param>
    /// <param name="destination">The packed destination with RGB in the first three lanes.</param>
    /// <param name="stride">The distance between output pixels.</param>
    /// <param name="premultiplied">Whether to divide by alpha before applying Lab offsets.</param>
    /// <param name="token">Cancels row conversion.</param>
    /// <returns>The number of pixels converted without resampling.</returns>
    internal static int Write(
        scoped in Jpeg2000LabRowChannels source,
        in Jpeg2000LabRanges ranges,
        in Jpeg2000LabProjection projection,
        Span<byte> destination,
        int stride,
        bool premultiplied,
        CancellationToken token)
    {
        var width = destination.Length / stride;
        if (!Avx.IsSupported || !CanReadDirect(source, width, premultiplied))
        {
            return 0;
        }

        var x = 0;
        var lanes = Vector256<double>.Count;
        var alphaMaximum = Vector256.Create((double)source.Alpha.Maximum);
        for (; x <= width - lanes; x += lanes)
        {
            Jpeg2000RowWriter.CheckCancellation(x, token);
            var coverage = Vector256<double>.AllBitsSet;
            var inverse = Vector256<double>.One;
            if (premultiplied)
            {
                var alpha = Vector256.Min(Load(source.Alpha.Samples, x), alphaMaximum);
                coverage = Vector256.GreaterThan(alpha, Vector256<double>.Zero);
                inverse = alphaMaximum / Vector256.Max(alpha, Vector256<double>.One);
            }

            var lightness = ranges.Lightness.Decode(Load(source.Lightness.Samples, x), inverse);
            var greenRed = ranges.A.Decode(Load(source.GreenRed.Samples, x), inverse);
            var blueYellow = ranges.B.Decode(Load(source.BlueYellow.Samples, x), inverse);
            IccLookupProfileConnectionSpace.FromLabRelative(lightness, greenRed, blueYellow, out var tristimulusX, out var tristimulusY, out var tristimulusZ);
            Store(projection, tristimulusX & coverage, tristimulusY & coverage, tristimulusZ & coverage, destination[(x * stride)..], stride);
        }

        return x;
    }

    /// <summary>Checks whether the channels can be indexed directly without palette or grid mapping.</summary>
    /// <param name="source">The mapped channels.</param>
    /// <param name="width">The number of output columns.</param>
    /// <param name="associated">Whether alpha must also support direct access.</param>
    /// <returns>Whether every required channel is contiguous and unpaletted.</returns>
    private static bool CanReadDirect(scoped in Jpeg2000LabRowChannels source, int width, bool associated) =>
        Direct(source.Lightness, width) && Direct(source.GreenRed, width) && Direct(source.BlueYellow, width) && (!associated || Direct(source.Alpha, width));

    /// <summary>Checks a single sample route for direct vector loads.</summary>
    /// <param name="channel">The sample route.</param>
    /// <param name="width">The required width.</param>
    /// <returns>Whether the requested samples are available in order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Direct(Jpeg2000RowChannel channel, int width) => channel.Palette.IsEmpty && channel.IsContiguous(width);

    /// <summary>Reads one full group of signed or unsigned native codes with no precision loss.</summary>
    /// <param name="samples">The contiguous native sample row.</param>
    /// <param name="index">The first pixel of the group.</param>
    /// <returns>The converted samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<double> Load(ReadOnlySpan<int> samples, int index) => Avx.ConvertToVector256Double(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(samples), (nuint)index));

    /// <summary>Projects and stores four RGB triples without a temporary raster.</summary>
    /// <param name="matrix">The white-adapted projection.</param>
    /// <param name="x">Four relative X values.</param>
    /// <param name="y">Four relative Y values.</param>
    /// <param name="z">Four relative Z values.</param>
    /// <param name="destination">The destination at the first output pixel.</param>
    /// <param name="stride">The distance between output pixels.</param>
    private static void Store(in Jpeg2000LabProjection matrix, Vector256<double> x, Vector256<double> y, Vector256<double> z, Span<byte> destination, int stride)
    {
        var red = (x * matrix.X.GetElement(0)) + (y * matrix.Y.GetElement(0)) + (z * matrix.Z.GetElement(0));
        var green = (x * matrix.X.GetElement(1)) + (y * matrix.Y.GetElement(1)) + (z * matrix.Z.GetElement(1));
        var blue = (x * matrix.X.GetElement(Blue)) + (y * matrix.Y.GetElement(Blue)) + (z * matrix.Z.GetElement(Blue));
        StorePixel(red.GetElement(0), green.GetElement(0), blue.GetElement(0), destination);
        StorePixel(red.GetElement(1), green.GetElement(1), blue.GetElement(1), destination[stride..]);
        StorePixel(red.GetElement(Blue), green.GetElement(Blue), blue.GetElement(Blue), destination[(stride * Blue)..]);
        StorePixel(red.GetElement(LastPixel), green.GetElement(LastPixel), blue.GetElement(LastPixel), destination[(stride * LastPixel)..]);
    }

    /// <summary>Rounds and stores one display pixel.</summary>
    /// <param name="red">The linear red component.</param>
    /// <param name="green">The linear green component.</param>
    /// <param name="blue">The linear blue component.</param>
    /// <param name="destination">The three output bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StorePixel(double red, double green, double blue, Span<byte> destination)
    {
        destination[0] = IccSrgbTransfer.Encode(red);
        destination[1] = IccSrgbTransfer.Encode(green);
        destination[Blue] = IccSrgbTransfer.Encode(blue);
    }
}
