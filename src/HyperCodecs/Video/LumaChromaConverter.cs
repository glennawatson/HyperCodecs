// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video;

/// <summary>Turns planar YUV pictures into blue, green, red and alpha bytes.</summary>
public static class LumaChromaConverter
{
    /// <summary>Converts a decoded picture.</summary>
    /// <param name="frame">The picture.</param>
    /// <param name="matrix">The weights.</param>
    /// <param name="blueGreenRedAlpha">Receives <c>Width * Height * 4</c> bytes: blue, green, red, alpha for each pixel.</param>
    /// <exception cref="ArgumentException"><paramref name="blueGreenRedAlpha"/> is too short.</exception>
    public static void ToBlueGreenRedAlpha(VideoFrame frame, in ColorMatrix matrix, Span<byte> blueGreenRedAlpha)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.BitsPerSample > VideoFrame.ByteSampleBits)
        {
            LumaChromaWidePreview.ToBlueGreenRedAlpha(frame, matrix, blueGreenRedAlpha);
            return;
        }

        ToBlueGreenRedAlpha(new LumaChromaPlanes(frame.Y, frame.U, frame.V, frame.Width, frame.Height, frame.HorizontalChromaShift, frame.VerticalChromaShift), matrix, blueGreenRedAlpha);
    }

    /// <summary>Converts the planes of a picture.</summary>
    /// <param name="planes">The planes.</param>
    /// <param name="matrix">The weights.</param>
    /// <param name="blueGreenRedAlpha">Receives <c>Width * Height * 4</c> bytes: blue, green, red, alpha for each pixel.</param>
    /// <exception cref="ArgumentException"><paramref name="blueGreenRedAlpha"/> is too short.</exception>
    public static void ToBlueGreenRedAlpha(LumaChromaPlanes planes, in ColorMatrix matrix, Span<byte> blueGreenRedAlpha)
    {
        var width = planes.Width;
        if (blueGreenRedAlpha.Length < width * planes.Height * sizeof(int))
        {
            throw new ArgumentException("The destination is too short for the picture.", nameof(blueGreenRedAlpha));
        }

        var chromaWidth = planes.ChromaWidth;
        var pixels = MemoryMarshal.Cast<byte, int>(blueGreenRedAlpha);
        for (var row = 0; row < planes.Height; row++)
        {
            var chroma = (row >> planes.VerticalShift) * chromaWidth;
            var y = planes.Y.Slice(row * width, width);
            var u = planes.U.Slice(chroma, chromaWidth);
            var v = planes.V.Slice(chroma, chromaWidth);
            var target = pixels.Slice(row * width, width);
            if (planes.HorizontalShift == 0)
            {
                ConvertFullChromaRow(y, u, v, matrix, target);
            }
            else
            {
                ConvertRow(y, u, v, matrix, target);
            }
        }
    }

    /// <summary>Converts one row of pixels.</summary>
    /// <param name="y">The luma samples of the row.</param>
    /// <param name="u">The Cb samples of the row, one for every two pixels.</param>
    /// <param name="v">The Cr samples of the row, one for every two pixels.</param>
    /// <param name="matrix">The weights.</param>
    /// <param name="pixels">Receives a pixel for each luma sample, as blue in the lowest byte and alpha in the highest.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ConvertRow(ReadOnlySpan<byte> y, ReadOnlySpan<byte> u, ReadOnlySpan<byte> v, in ColorMatrix matrix, Span<int> pixels) =>
        ConvertRow(y, u, v, matrix, pixels, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);

    /// <summary>Converts one row of pixels, choosing which vector width to use.</summary>
    /// <param name="y">The luma samples of the row.</param>
    /// <param name="u">The Cb samples of the row, one for every two pixels.</param>
    /// <param name="v">The Cr samples of the row, one for every two pixels.</param>
    /// <param name="matrix">The weights.</param>
    /// <param name="pixels">Receives a pixel for each luma sample, as blue in the lowest byte and alpha in the highest.</param>
    /// <param name="useVector256">Whether to convert with 256-bit vectors.</param>
    /// <param name="useVector128">Whether to convert with 128-bit vectors when 256-bit vectors are not used.</param>
    internal static void ConvertRow(ReadOnlySpan<byte> y, ReadOnlySpan<byte> u, ReadOnlySpan<byte> v, in ColorMatrix matrix, Span<int> pixels, bool useVector256, bool useVector128)
    {
        var done = 0;
        if (useVector256)
        {
            done = LumaChromaKernel256.Convert(y, u, v, matrix, pixels);
        }
        else if (useVector128)
        {
            done = LumaChromaKernel128.Convert(y, u, v, matrix, pixels);
        }

        for (var x = done; x < y.Length; x++)
        {
            pixels[x] = Pixel(y[x], u[x >> 1], v[x >> 1], matrix);
        }
    }

    /// <summary>Converts one pixel with whole numbers; the vector loops give the same result.</summary>
    /// <param name="lumaSample">The luma sample.</param>
    /// <param name="blueDifference">The Cb sample.</param>
    /// <param name="redDifference">The Cr sample.</param>
    /// <param name="matrix">The weights.</param>
    /// <returns>The pixel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Pixel(int lumaSample, int blueDifference, int redDifference, in ColorMatrix matrix)
    {
        var luma = (matrix.LumaScale * (lumaSample - matrix.LumaOffset)) + LumaChromaConstants.Rounding;
        var centeredBlueDifference = blueDifference - LumaChromaConstants.ColorCentre;
        var centeredRedDifference = redDifference - LumaChromaConstants.ColorCentre;
        var red = Channel(luma + (matrix.RedFromChromaRed * centeredRedDifference));
        var green = Channel(luma + (matrix.GreenFromChromaBlue * centeredBlueDifference) + (matrix.GreenFromChromaRed * centeredRedDifference));
        var blue = Channel(luma + (matrix.BlueFromChromaBlue * centeredBlueDifference));
        return LumaChromaConstants.OpaqueAlpha | (red << LumaChromaConstants.RedShift) | (green << LumaChromaConstants.GreenShift) | blue;
    }

    /// <summary>Converts a row with one Cb and one Cr sample per pixel.</summary>
    /// <param name="y">The luma samples.</param>
    /// <param name="u">The Cb samples.</param>
    /// <param name="v">The Cr samples.</param>
    /// <param name="matrix">The conversion coefficients.</param>
    /// <param name="pixels">The converted pixels.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ConvertFullChromaRow(ReadOnlySpan<byte> y, ReadOnlySpan<byte> u, ReadOnlySpan<byte> v, in ColorMatrix matrix, Span<int> pixels) =>
        ConvertFullChromaRow(y, u, v, matrix, pixels, Vector128.IsHardwareAccelerated);

    /// <summary>Converts a row with one Cb and one Cr sample per pixel, choosing whether to use vectors.</summary>
    /// <param name="y">The luma samples.</param>
    /// <param name="u">The Cb samples.</param>
    /// <param name="v">The Cr samples.</param>
    /// <param name="matrix">The conversion coefficients.</param>
    /// <param name="pixels">The converted pixels.</param>
    /// <param name="vectorize">Whether to convert with vectors.</param>
    internal static void ConvertFullChromaRow(ReadOnlySpan<byte> y, ReadOnlySpan<byte> u, ReadOnlySpan<byte> v, in ColorMatrix matrix, Span<int> pixels, bool vectorize)
    {
        var done = vectorize ? LumaChromaKernel128.ConvertFullChroma(y, u, v, matrix, pixels) : 0;
        for (var x = done; x < y.Length; x++)
        {
            pixels[x] = Pixel(y[x], u[x], v[x], matrix);
        }
    }

    /// <summary>Drops the fractional bits of a channel and keeps it within a byte.</summary>
    /// <param name="value">The channel with its fractional bits.</param>
    /// <returns>The channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Channel(int value) => Math.Clamp(value >> LumaChromaConstants.FractionBits, 0, LumaChromaConstants.ChannelMaximum);
}
