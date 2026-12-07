// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using static HyperCodecs.Images.Ycc601Weights;

namespace HyperCodecs.Images.Tiff;

/// <summary>Converts four packed RGBA pixels at a time for the TIFF YCbCr writer.</summary>
internal static class TiffYCbCrEncoderVectors
{
    /// <summary>The shift from the second byte of a packed pixel to the first.</summary>
    private const int GreenShift = 8;

    /// <summary>The shift from the third byte of a packed pixel to the first.</summary>
    private const int BlueShift = 16;

    /// <summary>The horizontal size of a two-pixel sampling group.</summary>
    private const int Pair = 2;

    /// <summary>The output bytes for a 2-by-2 sampling unit.</summary>
    private const int HalfBothUnitBytes = 6;

    /// <summary>The amount of output covered per cancellation poll.</summary>
    private const int CancellationMask = 0x3FF;

    /// <summary>Removes the unused fourth byte from four packed YCbCr words.</summary>
    private static readonly Vector128<byte> Triples =
        Vector128.Create((byte)0x00, 0x01, 0x02, 0x04, 0x05, 0x06, 0x08, 0x09, 0x0A, 0x0C, 0x0D, 0x0E, 0x80, 0x80, 0x80, 0x80);

    /// <summary>Exchanges neighbors in each pair for horizontal summing.</summary>
    private static readonly Vector128<int> PairNeighbors = Vector128.Create(1, 0, 0x03, Pair);

    /// <summary>Packs the full-resolution part of a row, leaving fewer than four pixels to the scalar path.</summary>
    /// <param name="pixels">The complete source row.</param>
    /// <param name="output">The corresponding YCbCr output.</param>
    /// <param name="cancellationToken">Cancels a long row conversion.</param>
    /// <returns>The number of pixels converted.</returns>
    internal static int WriteFull(ReadOnlySpan<byte> pixels, Span<byte> output, CancellationToken cancellationToken)
    {
        const int ChromaCenter = 128;
        var count = Vector128<int>.Count;
        var bias = Vector128.Create(ChromaCenter);
        var maximum = Vector128.Create((int)byte.MaxValue);
        var consumed = 0;
        var written = 0;
        while (consumed <= pixels.Length - Vector128<byte>.Count)
        {
            if ((consumed & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var rgb = RgbLanes.Read(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(pixels), (nuint)consumed));
            var y = Luma(rgb);
            var cb = Vector128.Min(Apply(rgb, CbRed, CbGreen, PositiveChromaWeight) + bias, maximum);
            var cr = Vector128.Min(Apply(rgb, PositiveChromaWeight, CrGreen, CrBlue) + bias, maximum);
            var packed = (y | (cb << GreenShift) | (cr << BlueShift)).AsByte();
            var triples = Vector128.Shuffle(packed, Triples);
            MemoryMarshal.Write(output[written..], triples.GetLower());
            MemoryMarshal.Write(output[(written + sizeof(ulong))..], triples.AsUInt32()[Pair]);
            consumed += count * ImageSize.PixelBytes;
            written += count * TiffRgb8.Components;
        }

        return consumed / ImageSize.PixelBytes;
    }

    /// <summary>Converts two 2-by-2 units per iteration, leaving a possible final unit to the general path.</summary>
    /// <param name="pixels">Two packed RGBA rows.</param>
    /// <param name="stride">The size of one row.</param>
    /// <param name="output">The encoded units in left-to-right order.</param>
    /// <param name="cancellationToken">Cancels a large row conversion.</param>
    /// <returns>The number of source bytes converted from each row.</returns>
    internal static int WriteHalfBoth(ReadOnlySpan<byte> pixels, int stride, Span<byte> output, CancellationToken cancellationToken)
    {
        ref var start = ref MemoryMarshal.GetReference(pixels);
        var position = 0;
        while (position <= stride - Vector128<byte>.Count)
        {
            if ((position & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var top = RgbLanes.Read(Vector128.LoadUnsafe(ref start, (nuint)position));
            var bottom = RgbLanes.Read(Vector128.LoadUnsafe(ref start, (nuint)(position + stride)));
            var upperY = PackedRgbaSamples.PackChannels(Luma(top).AsUInt32());
            var lowerY = PackedRgbaSamples.PackChannels(Luma(bottom).AsUInt32());
            var sum = new RgbLanes(
                SumPairs(top.Red + bottom.Red),
                SumPairs(top.Green + bottom.Green),
                SumPairs(top.Blue + bottom.Blue));
            var cb = AverageChroma(sum, CbRed, CbGreen, PositiveChromaWeight);
            var cr = AverageChroma(sum, PositiveChromaWeight, CrGreen, CrBlue);
            var chroma = cb | (cr << GreenShift);
            var first = (upperY & ushort.MaxValue) | (lowerY << BlueShift);
            var second = (upperY >> BlueShift) | (lowerY & ((uint)ushort.MaxValue << BlueShift));
            MemoryMarshal.Write(output, first);
            MemoryMarshal.Write(output[sizeof(uint)..], (ushort)chroma[0]);
            MemoryMarshal.Write(output[HalfBothUnitBytes..], second);
            MemoryMarshal.Write(output[(HalfBothUnitBytes + sizeof(uint))..], (ushort)chroma[Pair]);
            position += Vector128<byte>.Count;
            output = output[(HalfBothUnitBytes + HalfBothUnitBytes)..];
        }

        return position;
    }

    /// <summary>Writes one centered unit with two or four horizontal pixels.</summary>
    /// <param name="pixels">The RGBA starting at the unit's first pixel.</param>
    /// <param name="stride">The source bytes between rows.</param>
    /// <param name="sampling">The luma dimensions of the sampling unit.</param>
    /// <param name="logPixels">The averaging shift.</param>
    /// <param name="output">The encoded luma and chroma bytes.</param>
    internal static void WriteSampledUnit(ReadOnlySpan<byte> pixels, int stride, ImageSize sampling, int logPixels, Span<byte> output)
    {
        if (sampling.Width == Pair)
        {
            WritePair(pixels, stride, sampling.Height, logPixels, output);
            return;
        }

        var red = Vector128<int>.Zero;
        var green = Vector128<int>.Zero;
        var blue = Vector128<int>.Zero;
        for (var row = 0; row < sampling.Height; row++)
        {
            var rgba = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(pixels), (nuint)(row * stride));
            var rgb = RgbLanes.Read(rgba);
            red += rgb.Red;
            green += rgb.Green;
            blue += rgb.Blue;
            MemoryMarshal.Write(output, PackedRgbaSamples.PackChannels(Luma(rgb).AsUInt32()));
            output = output[sampling.Width..];
        }

        TiffYCbCrEncoderRows.StoreChroma(output, Vector128.Sum(red), Vector128.Sum(green), Vector128.Sum(blue), logPixels);
    }

    /// <summary>Loads two columns at a time and places the two rows in a single four-pixel vector.</summary>
    /// <param name="pixels">The source starting at the first pixel.</param>
    /// <param name="stride">The source row size.</param>
    /// <param name="height">One or two luma rows.</param>
    /// <param name="logPixels">The averaging shift.</param>
    /// <param name="output">The interleaved sampling unit.</param>
    private static void WritePair(ReadOnlySpan<byte> pixels, int stride, int height, int logPixels, Span<byte> output)
    {
        ref var start = ref MemoryMarshal.GetReference(pixels);
        var top = Vector64.LoadUnsafe(ref start);
        var bottom = height == 1 ? Vector64<byte>.Zero : Vector64.LoadUnsafe(ref start, (nuint)stride);
        var rgb = RgbLanes.Read(Vector128.Create(top, bottom));
        var luma = PackedRgbaSamples.PackChannels(Luma(rgb).AsUInt32());
        var count = Pair * height;
        if (height == 1)
        {
            MemoryMarshal.Write(output, (ushort)luma);
        }
        else
        {
            MemoryMarshal.Write(output, luma);
        }

        TiffYCbCrEncoderRows.StoreChroma(output[count..], Vector128.Sum(rgb.Red), Vector128.Sum(rgb.Green), Vector128.Sum(rgb.Blue), logPixels);
    }

    /// <summary>Returns four rounded luma codes.</summary>
    /// <param name="rgb">The three component vectors.</param>
    /// <returns>One luma in each lane.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Luma(in RgbLanes rgb) => Apply(rgb, LumaRed, LumaGreen, LumaBlue);

    /// <summary>Applies one fixed-point coefficient row to four RGB pixels.</summary>
    /// <param name="rgb">The three component vectors.</param>
    /// <param name="red">The red multiplier.</param>
    /// <param name="green">The green multiplier.</param>
    /// <param name="blue">The blue multiplier.</param>
    /// <returns>Signed codes before the chroma bias or clamp.</returns>
    private static Vector128<int> Apply(in RgbLanes rgb, int red, int green, int blue) =>
        ((rgb.Red * red) + (rgb.Green * green) + (rgb.Blue * blue) + Vector128.Create(Round)) >> WeightBits;

    /// <summary>Adds each pair of consecutive component lanes.</summary>
    /// <param name="values">The component values after vertical summing.</param>
    /// <returns>One sum replicated in each pair of adjacent lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> SumPairs(Vector128<int> values) => values + Vector128.Shuffle(values, PairNeighbors);

    /// <summary>Computes chroma from the RGB sums of four pixels without rounding twice.</summary>
    /// <param name="sum">The component sums.</param>
    /// <param name="red">The red multiplier.</param>
    /// <param name="green">The green multiplier.</param>
    /// <param name="blue">The blue multiplier.</param>
    /// <returns>The rounded, biased chroma codes.</returns>
    private static Vector128<int> AverageChroma(in RgbLanes sum, int red, int green, int blue)
    {
        const int Shift = WeightBits + Pair;
        const int Bias = 128;
        const int RoundAndBias = (Round << Pair) + (Bias << Shift);
        var value = ((sum.Red * red) + (sum.Green * green) + (sum.Blue * blue) + Vector128.Create(RoundAndBias)) >> Shift;
        return Vector128.Min(value, Vector128.Create((int)byte.MaxValue));
    }

    /// <summary>The channels of four RGBA pixels widened into separate integer lanes.</summary>
    /// <param name="Red">The red component.</param>
    /// <param name="Green">The green component.</param>
    /// <param name="Blue">The blue component.</param>
    private readonly record struct RgbLanes(Vector128<int> Red, Vector128<int> Green, Vector128<int> Blue)
    {
        /// <summary>Separates RGB while discarding alpha.</summary>
        /// <param name="rgba">Four little-endian RGBA pixels.</param>
        /// <returns>The unpacked color lanes.</returns>
        internal static RgbLanes Read(Vector128<byte> rgba)
        {
            var packed = rgba.AsUInt32();
            var mask = Vector128.Create((uint)byte.MaxValue);
            return new((packed & mask).AsInt32(), ((packed >> GreenShift) & mask).AsInt32(), ((packed >> BlueShift) & mask).AsInt32());
        }
    }
}
