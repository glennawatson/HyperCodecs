// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video;

/// <summary>Turns planar YUV pictures into blue, green, red and alpha bytes.</summary>
public static class YuvConverter
{
    /// <summary>Converts a decoded picture.</summary>
    /// <param name="frame">The picture.</param>
    /// <param name="matrix">The weights.</param>
    /// <param name="bgra">Receives <c>Width * Height * 4</c> bytes: blue, green, red, alpha for each pixel.</param>
    /// <exception cref="ArgumentException"><paramref name="bgra"/> is too short.</exception>
    public static void ToBgra(VideoFrame frame, in ColorMatrix matrix, Span<byte> bgra)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.BitsPerSample > VideoFrame.ByteSampleBits)
        {
            YuvWidePreview.ToBgra(frame, matrix, bgra);
            return;
        }

        ToBgra(new YuvPlanes(frame.Y, frame.U, frame.V, frame.Width, frame.Height, frame.HorizontalChromaShift, frame.VerticalChromaShift), matrix, bgra);
    }

    /// <summary>Converts the planes of a picture.</summary>
    /// <param name="planes">The planes.</param>
    /// <param name="matrix">The weights.</param>
    /// <param name="bgra">Receives <c>Width * Height * 4</c> bytes: blue, green, red, alpha for each pixel.</param>
    /// <exception cref="ArgumentException"><paramref name="bgra"/> is too short.</exception>
    public static void ToBgra(YuvPlanes planes, in ColorMatrix matrix, Span<byte> bgra)
    {
        var width = planes.Width;
        if (bgra.Length < width * planes.Height * sizeof(int))
        {
            throw new ArgumentException("The destination is too short for the picture.", nameof(bgra));
        }

        var chromaWidth = planes.ChromaWidth;
        var pixels = MemoryMarshal.Cast<byte, int>(bgra);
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
    public static void ConvertRow(ReadOnlySpan<byte> y, ReadOnlySpan<byte> u, ReadOnlySpan<byte> v, in ColorMatrix matrix, Span<int> pixels)
    {
        var done = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            done = YuvKernel256.Convert(y, u, v, matrix, pixels);
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            done = YuvKernel128.Convert(y, u, v, matrix, pixels);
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
        var luma = (matrix.LumaScale * (lumaSample - matrix.LumaOffset)) + YuvConstants.Rounding;
        var centeredBlueDifference = blueDifference - YuvConstants.ColorCentre;
        var centeredRedDifference = redDifference - YuvConstants.ColorCentre;
        var red = Channel(luma + (matrix.RedFromCr * centeredRedDifference));
        var green = Channel(luma + (matrix.GreenFromCb * centeredBlueDifference) + (matrix.GreenFromCr * centeredRedDifference));
        var blue = Channel(luma + (matrix.BlueFromCb * centeredBlueDifference));
        return YuvConstants.OpaqueAlpha | (red << YuvConstants.RedShift) | (green << YuvConstants.GreenShift) | blue;
    }

    /// <summary>Converts a row with one Cb and one Cr sample per pixel.</summary>
    /// <param name="y">The luma samples.</param>
    /// <param name="u">The Cb samples.</param>
    /// <param name="v">The Cr samples.</param>
    /// <param name="matrix">The conversion coefficients.</param>
    /// <param name="pixels">The converted pixels.</param>
    internal static void ConvertFullChromaRow(ReadOnlySpan<byte> y, ReadOnlySpan<byte> u, ReadOnlySpan<byte> v, in ColorMatrix matrix, Span<int> pixels)
    {
        var done = Vector128.IsHardwareAccelerated ? YuvKernel128.ConvertFullChroma(y, u, v, matrix, pixels) : 0;
        for (var x = done; x < y.Length; x++)
        {
            pixels[x] = Pixel(y[x], u[x], v[x], matrix);
        }
    }

    /// <summary>Drops the fractional bits of a channel and keeps it within a byte.</summary>
    /// <param name="value">The channel with its fractional bits.</param>
    /// <returns>The channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Channel(int value) => Math.Clamp(value >> YuvConstants.FractionBits, 0, YuvConstants.ChannelMax);
}
