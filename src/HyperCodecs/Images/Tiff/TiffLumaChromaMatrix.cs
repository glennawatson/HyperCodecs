// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Applies TIFF coding-range expansion and the red-green-blue transform from Sections 20 and 21.</summary>
/// <param name="YBlack">The first reference luma code.</param>
/// <param name="ChromaBlueBlack">The neutral blue chroma code.</param>
/// <param name="ChromaRedBlack">The neutral red chroma code.</param>
/// <param name="Y">The red-green-blue multipliers for luma.</param>
/// <param name="ChromaBlue">The red-green-blue multipliers for blue chroma.</param>
/// <param name="ChromaRed">The red-green-blue multipliers for red chroma.</param>
internal readonly record struct TiffLumaChromaMatrix(float YBlack, float ChromaBlueBlack, float ChromaRedBlack, Vector128<float> Y, Vector128<float> ChromaBlue, Vector128<float> ChromaRed)
{
    /// <summary>The centered chroma code in the common full-range layout.</summary>
    private const int ChromaCenter = 128;

    /// <summary>The positive chroma coding span defined by TIFF 6.0.</summary>
    private const int ChromaRange = 127;

    /// <summary>The offset for rounding to the nearest displayed byte.</summary>
    private const float Rounding = 0.5F;

    /// <summary>The denominator of the Rec. 601 default coefficients.</summary>
    private const double LumaDenominator = 1_000;

    /// <summary>The Rec. 601 red coefficient.</summary>
    private const double LumaRed = 299 / LumaDenominator;

    /// <summary>The Rec. 601 green coefficient.</summary>
    private const double LumaGreen = 587 / LumaDenominator;

    /// <summary>The Rec. 601 blue coefficient.</summary>
    private const double LumaBlue = 114 / LumaDenominator;

    /// <summary>Reads the directory's reference codes and conversion weights.</summary>
    /// <param name="header">The byte order of the directory.</param>
    /// <param name="lumaCoefficients">The encoded luma coefficients, when present.</param>
    /// <param name="referenceCodes">The encoded black and white codes, when present.</param>
    /// <returns>The combined coding-range and color transform.</returns>
    internal static TiffLumaChromaMatrix Read(TiffDirectoryHeader header, ReadOnlySpan<byte> lumaCoefficients, ReadOnlySpan<byte> referenceCodes)
    {
        Span<double> coefficients = [LumaRed, LumaGreen, LumaBlue];
        Span<double> range = [0, byte.MaxValue, ChromaCenter, byte.MaxValue, ChromaCenter, byte.MaxValue];
        ReadRationals(header, lumaCoefficients, coefficients);
        ReadRationals(header, referenceCodes, range);
        return Create(coefficients, range);
    }

    /// <summary>Writes an opaque red-green-blue-alpha pixel from luma and reconstructed chroma.</summary>
    /// <param name="matrix">The coding ranges and color weights.</param>
    /// <param name="y">The source luma code.</param>
    /// <param name="chromaBlue">The reconstructed blue chroma code.</param>
    /// <param name="chromaRed">The reconstructed red chroma code.</param>
    /// <param name="target">The destination pixel.</param>
    internal static void Write(in TiffLumaChromaMatrix matrix, float y, float chromaBlue, float chromaRed, Span<byte> target)
    {
        y -= matrix.YBlack;
        chromaBlue -= matrix.ChromaBlueBlack;
        chromaRed -= matrix.ChromaRedBlack;
        if (Vector128.IsHardwareAccelerated)
        {
            var values = (matrix.Y * Vector128.Create(y)) + (matrix.ChromaBlue * Vector128.Create(chromaBlue)) + (matrix.ChromaRed * Vector128.Create(chromaRed));
            var clipped = Vector128.Clamp(values + Vector128.Create(Rounding), Vector128<float>.Zero, Vector128.Create((float)byte.MaxValue));
            var channels = Vector128.ConvertToInt32Native(clipped).AsUInt32().WithElement(ImageSize.PixelBytes - 1, byte.MaxValue);
            MemoryMarshal.Write(target, PackedRedGreenBlueAlphaSamples.PackChannels(channels));
            return;
        }

        for (var channel = 0; channel < TiffRedGreenBlue8.Components; channel++)
        {
            target[channel] = Round((matrix.Y[channel] * y) + (matrix.ChromaBlue[channel] * chromaBlue) + (matrix.ChromaRed[channel] * chromaRed));
        }

        target[ImageSize.PixelBytes - 1] = byte.MaxValue;
    }

    /// <summary>Combines the two Section 20 and 21 transforms into one multiply-and-add per input component.</summary>
    /// <param name="coefficients">The three luma contributions.</param>
    /// <param name="range">The three reference code pairs in Y, blue chroma, red chroma order.</param>
    /// <returns>The red-green-blue matrix and source offsets.</returns>
    /// <exception cref="InvalidDataException">The luma coefficients or coding ranges cannot describe a transform.</exception>
    private static TiffLumaChromaMatrix Create(ReadOnlySpan<double> coefficients, ReadOnlySpan<double> range)
    {
        const int Blue = 2;
        const int ChromaBlueWhite = 3;
        const int ChromaRedBlackIndex = 4;
        const int ChromaRedWhite = 5;
        const int ChromaFactor = 2;
        var red = coefficients[0];
        var green = coefficients[1];
        var blue = coefficients[Blue];
        if (red > 1 || green is <= 0 or > 1 || blue > 1 || range[1] <= range[0] || range[ChromaBlueWhite] <= range[Blue] || range[ChromaRedWhite] <= range[ChromaRedBlackIndex])
        {
            throw new InvalidDataException("Invalid TIFF YCbCr coefficients or reference codes.");
        }

        var luma = byte.MaxValue / (range[1] - range[0]);
        var chromaBlue = ChromaFactor * (1 - blue) * ChromaRange / (range[ChromaBlueWhite] - range[Blue]);
        var chromaRed = ChromaFactor * (1 - red) * ChromaRange / (range[ChromaRedWhite] - range[ChromaRedBlackIndex]);
        return new(
            (float)range[0],
            (float)range[Blue],
            (float)range[ChromaRedBlackIndex],
            Vector128.Create((float)luma, (float)(luma * (1 - blue - red) / green), (float)luma, 0),
            Vector128.Create(0, (float)(-blue * chromaBlue / green), (float)chromaBlue, 0),
            Vector128.Create((float)chromaRed, (float)(-red * chromaRed / green), 0, 0));
    }

    /// <summary>Reads rational metadata without allocating an expanded field.</summary>
    /// <param name="header">The byte order of the directory.</param>
    /// <param name="data">The encoded color metadata.</param>
    /// <param name="values">The defaults to replace if the field is present.</param>
    /// <exception cref="InvalidDataException">The value count or denominator is invalid.</exception>
    private static void ReadRationals(TiffDirectoryHeader header, ReadOnlySpan<byte> data, scoped Span<double> values)
    {
        const int RationalBytes = sizeof(uint) + sizeof(uint);
        if (data.IsEmpty)
        {
            return;
        }

        if (data.Length != values.Length * RationalBytes)
        {
            throw new InvalidDataException("A TIFF YCbCr field has the wrong rational count.");
        }

        for (var index = 0; index < values.Length; index++)
        {
            var numerator = header.ReadUInt32(data);
            var denominator = header.ReadUInt32(data[sizeof(uint)..]);
            if (denominator == 0)
            {
                throw new InvalidDataException("A TIFF YCbCr rational has a zero denominator.");
            }

            values[index] = numerator / (double)denominator;
            data = data[RationalBytes..];
        }
    }

    /// <summary>Rounds and clips a displayed sample to the byte range.</summary>
    /// <param name="value">The color before clipping.</param>
    /// <returns>The output sample.</returns>
    private static byte Round(float value) => (byte)Math.Clamp(value + Rounding, 0, byte.MaxValue);
}
