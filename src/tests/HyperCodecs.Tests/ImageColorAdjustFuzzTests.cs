// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks colour matrices on generated premultiplied rows and generated matrices.</summary>
public sealed class ImageColorAdjustFuzzTests
{
    /// <summary>The generated cases per property.</summary>
    private const int Cases = 400;

    /// <summary>The longest generated row in pixels.</summary>
    private const int PixelLimit = 70;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of the alpha byte.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The largest generated weight, either sign.</summary>
    private const float WeightLimit = 2F;

    /// <summary>The largest generated offset, either sign.</summary>
    private const float OffsetLimit = 1F;

    /// <summary>The largest channel value.</summary>
    private const double ChannelMax = byte.MaxValue;

    /// <summary>Checks the 256-bit, 128-bit and scalar paths write identical bytes.</summary>
    [Test]
    public void Apply_GeneratedRows_EveryPathWritesTheSameBytes() =>
        Generate().Sample(CheckPaths, seed: "6vBr3Sy0gT8h", iter: Cases, threads: 1);

    /// <summary>Checks each output stays premultiplied and within one step of the exact result.</summary>
    [Test]
    public void Apply_GeneratedRows_StayWithinOneStepOfTheExactResult() =>
        Generate().Sample(CheckExact, seed: "7wCs4Tz1hU9i", iter: Cases, threads: 1);

    /// <summary>Generates a valid premultiplied row and a matrix.</summary>
    /// <returns>The case generator.</returns>
    private static Gen<ColorCase> Generate()
    {
        var weight = Gen.Float[-WeightLimit, WeightLimit];
        var offset = Gen.Float[-OffsetLimit, OffsetLimit];
        var rows = Gen.Select(weight, weight, weight, offset, static (red, green, blue, shift) => new ImageColorRow(red, green, blue, shift));
        var matrices = Gen.Select(rows, rows, rows, Gen.Float[0, 1], static (red, green, blue, alpha) => new ImageColorMatrix(red, green, blue, alpha));
        return Gen.Select(Gen.Int[1, PixelLimit], Gen.Int, matrices, static (length, seed, matrix) => new ColorCase(Row(length, seed), matrix));
    }

    /// <summary>Builds a premultiplied row whose colours never exceed their alpha.</summary>
    /// <param name="length">The pixels in the row.</param>
    /// <param name="seed">The random seed.</param>
    /// <returns>The row.</returns>
    private static byte[] Row(int length, int seed)
    {
        var random = new SeededRandom(seed);
        var row = new byte[length * PixelBytes];
        for (var pixel = 0; pixel < row.Length; pixel += PixelBytes)
        {
            var alpha = random.Next(byte.MaxValue + 1);
            row[pixel + AlphaIndex] = (byte)alpha;
            for (var channel = 0; channel < AlphaIndex; channel++)
            {
                row[pixel + channel] = (byte)random.Next(alpha + 1);
            }
        }

        return row;
    }

    /// <summary>Applies a case with every path and requires identical bytes.</summary>
    /// <param name="colorCase">The case.</param>
    /// <returns>Whether every path matches the scalar one.</returns>
    private static bool CheckPaths(ColorCase colorCase)
    {
        var columns = ColorMatrixColumns.From(colorCase.Matrix);
        var scalar = colorCase.Row.ToArray();
        var narrow = colorCase.Row.ToArray();
        var wide = colorCase.Row.ToArray();
        ColorMatrixRows.Apply(scalar, columns, wide: false, narrow: false);
        ColorMatrixRows.Apply(narrow, columns, wide: false, Vector128.IsHardwareAccelerated);
        ColorMatrixRows.Apply(wide, columns, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);
        return narrow.AsSpan().SequenceEqual(scalar) && wide.AsSpan().SequenceEqual(scalar);
    }

    /// <summary>Applies a case and compares each channel with the exact result computed in double precision.</summary>
    /// <param name="colorCase">The case.</param>
    /// <returns>Whether every channel is premultiplied and within one step.</returns>
    private static bool CheckExact(ColorCase colorCase)
    {
        var output = colorCase.Row.ToArray();
        ColorMatrixRows.Apply(output, ColorMatrixColumns.From(colorCase.Matrix), Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated);
        for (var pixel = 0; pixel < output.Length; pixel += PixelBytes)
        {
            if (!PixelIsClose(colorCase.Row.AsSpan(pixel, PixelBytes), output.AsSpan(pixel, PixelBytes), colorCase.Matrix))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks one output pixel against the exact result.</summary>
    /// <param name="input">The input pixel.</param>
    /// <param name="output">The output pixel.</param>
    /// <param name="matrix">The matrix.</param>
    /// <returns>Whether the pixel is premultiplied and every channel is within one step.</returns>
    private static bool PixelIsClose(ReadOnlySpan<byte> input, ReadOnlySpan<byte> output, in ImageColorMatrix matrix)
    {
        double alpha = input[AlphaIndex];
        var newAlpha = alpha * matrix.Alpha;
        if (Math.Abs(output[AlphaIndex] - newAlpha) > 1)
        {
            return false;
        }

        ReadOnlySpan<ImageColorRow> rows = [matrix.Red, matrix.Green, matrix.Blue];
        for (var channel = 0; channel < AlphaIndex; channel++)
        {
            var row = rows[channel];
            var exact = matrix.Alpha * ((row.Red * (double)input[0]) + (row.Green * (double)input[1]) + (row.Blue * (double)input[2]) + (row.Offset * alpha));
            var limited = Math.Clamp(exact, 0, newAlpha);
            if (output[channel] > output[AlphaIndex] || Math.Abs(output[channel] - limited) > 1 || limited > ChannelMax)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A generated row and matrix.</summary>
    /// <param name="Row">The premultiplied row.</param>
    /// <param name="Matrix">The matrix.</param>
    private sealed record ColorCase(byte[] Row, ImageColorMatrix Matrix);
}
