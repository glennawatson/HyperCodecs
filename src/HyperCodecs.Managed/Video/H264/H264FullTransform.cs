// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Scales levels and applies the inverse transforms of H.264 (clause 8.5 of ITU-T H.264) on blocks of integers in raster order.</summary>
internal static class H264FullTransform
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The count four: a weight, a shift or a distance of four, such as the width of a 4x4 block.</summary>
    private const int Fourfold = 4;

    /// <summary>The count five: a weight or shift of five.</summary>
    private const int Fivefold = 5;

    /// <summary>The count six: the number of quantiser steps in a doubling of the step size, or a shift of six.</summary>
    private const int Sixfold = 6;

    /// <summary>The count seven: a rounding or a mask.</summary>
    private const int Sevenfold = 7;

    /// <summary>The number of quantiser steps in which the step size doubles.</summary>
    private const int StepsPerDoubling = 6;

    /// <summary>The quantiser from which the 4x4 scaling shifts to the left.</summary>
    private const int Shift4x4Start = 24;

    /// <summary>The quantiser from which the 8x8 and average level scaling shifts to the left.</summary>
    private const int Shift8x8Start = 36;

    /// <summary>The bits the 4x4 scaling drops.</summary>
    private const int Drop4x4 = 4;

    /// <summary>The bits the 8x8 scaling drops.</summary>
    private const int Drop8x8 = 6;

    /// <summary>The bits an inverse transform drops from its result.</summary>
    private const int ResultShift = 6;

    /// <summary>The rounding added before an inverse transform drops its bits.</summary>
    private const int ResultRounding = 32;

    /// <summary>The bits the chroma average levels of 4:2:0 video drop.</summary>
    private const int ChromaAverageShift = 5;

    /// <summary>The row size of a 4x4 block.</summary>
    private const int Four = 4;

    /// <summary>The row size of an 8x8 block.</summary>
    private const int Eight = 8;

    /// <summary>Scales the levels of a 4x4 block.</summary>
    /// <param name="block">The 16 coefficients in raster order.</param>
    /// <param name="quantiser">The quantiser parameter.</param>
    /// <param name="scale">The 16 level scale factors in raster order.</param>
    /// <param name="first">The first position to scale: 1 when the block's average level has been scaled already.</param>
    internal static void Scale4x4(Span<int> block, int quantiser, ReadOnlySpan<int> scale, int first)
    {
        var shift = quantiser / StepsPerDoubling;
        for (var index = first; index < block.Length; index++)
        {
            if (block[index] == 0)
            {
                continue;
            }

            var product = block[index] * scale[index];
            block[index] = quantiser >= Shift4x4Start ? product << (shift - Drop4x4) : (product + (1 << (Drop4x4 - 1 - shift))) >> (Drop4x4 - shift);
        }
    }

    /// <summary>Scales the levels of an 8x8 block.</summary>
    /// <param name="block">The 64 coefficients in raster order.</param>
    /// <param name="quantiser">The quantiser parameter.</param>
    /// <param name="scale">The 64 level scale factors in raster order.</param>
    internal static void Scale8x8(Span<int> block, int quantiser, ReadOnlySpan<int> scale)
    {
        var shift = quantiser / StepsPerDoubling;
        for (var index = 0; index < block.Length; index++)
        {
            if (block[index] == 0)
            {
                continue;
            }

            var product = block[index] * scale[index];
            block[index] = quantiser >= Shift8x8Start ? product << (shift - Drop8x8) : (product + (1 << (Drop8x8 - 1 - shift))) >> (Drop8x8 - shift);
        }
    }

    /// <summary>Transforms and scales the average levels of the 4x4 blocks of an Intra16x16 macroblock.</summary>
    /// <param name="block">The 16 levels as a 4x4 matrix in raster order, which the call replaces with the average level of each 4x4 block.</param>
    /// <param name="quantiser">The quantiser parameter.</param>
    /// <param name="scale">The level scale factor of the first coefficient.</param>
    internal static void LumaAverage(Span<int> block, int quantiser, int scale)
    {
        Hadamard4x4(block);
        var shift = quantiser / StepsPerDoubling;
        for (var index = 0; index < block.Length; index++)
        {
            var product = block[index] * scale;
            block[index] = quantiser >= Shift8x8Start ? product << (shift - Drop8x8) : (product + (1 << (Drop8x8 - 1 - shift))) >> (Drop8x8 - shift);
        }
    }

    /// <summary>Transforms and scales the average levels of the four chroma blocks of 4:2:0 video.</summary>
    /// <param name="block">The 4 levels as a 2x2 matrix in raster order, which the call replaces.</param>
    /// <param name="quantiser">The quantiser parameter.</param>
    /// <param name="scale">The level scale factor of the first coefficient.</param>
    internal static void ChromaAverage420(Span<int> block, int quantiser, int scale)
    {
        var a = block[0] + block[1];
        var b = block[0] - block[1];
        var c = block[2] + block[3];
        var d = block[2] - block[3];
        var shift = quantiser / StepsPerDoubling;
        block[0] = (((a + c) * scale) << shift) >> ChromaAverageShift;
        block[1] = (((b + d) * scale) << shift) >> ChromaAverageShift;
        block[2] = (((a - c) * scale) << shift) >> ChromaAverageShift;
        block[3] = (((b - d) * scale) << shift) >> ChromaAverageShift;
    }

    /// <summary>Transforms and scales the average levels of the eight chroma blocks of 4:2:2 video.</summary>
    /// <param name="block">The 8 levels as a matrix of 4 rows and 2 columns in raster order, which the call replaces.</param>
    /// <param name="quantiser">The quantiser parameter of the average levels, which is 3 more than the chroma quantiser.</param>
    /// <param name="scale">The level scale factor of the first coefficient for that quantiser.</param>
    internal static void ChromaAverage422(Span<int> block, int quantiser, int scale)
    {
        Span<int> rows = stackalloc int[Eight];
        for (var column = 0; column < Twice; column++)
        {
            var c0 = block[column];
            var c1 = block[Twice + column];
            var c2 = block[Fourfold + column];
            var c3 = block[Sixfold + column];
            rows[column] = c0 + c1 + c2 + c3;
            rows[Twice + column] = c0 + c1 - c2 - c3;
            rows[Fourfold + column] = c0 - c1 - c2 + c3;
            rows[Sixfold + column] = c0 - c1 + c2 - c3;
        }

        var shift = quantiser / StepsPerDoubling;
        for (var row = 0; row < Four; row++)
        {
            var sum = rows[row * Twice] + rows[(row * Twice) + 1];
            var difference = rows[row * Twice] - rows[(row * Twice) + 1];
            block[row * Twice] = Scale422(sum, quantiser, shift, scale);
            block[(row * Twice) + 1] = Scale422(difference, quantiser, shift, scale);
        }
    }

    /// <summary>Applies the inverse transform to a 4x4 block and rounds the result to residual samples.</summary>
    /// <param name="block">The 16 scaled coefficients in raster order, which the call replaces with residual samples.</param>
    internal static void Inverse4x4(Span<int> block)
    {
        for (var row = 0; row < Four; row++)
        {
            Butterfly4(block, row * Four, 1);
        }

        for (var column = 0; column < Four; column++)
        {
            Butterfly4(block, column, Four);
        }

        for (var index = 0; index < block.Length; index++)
        {
            block[index] = (block[index] + ResultRounding) >> ResultShift;
        }
    }

    /// <summary>Applies the inverse transform to an 8x8 block and rounds the result to residual samples.</summary>
    /// <param name="block">The 64 scaled coefficients in raster order, which the call replaces with residual samples.</param>
    internal static void Inverse8x8(Span<int> block)
    {
        for (var row = 0; row < Eight; row++)
        {
            Butterfly8(block, row * Eight, 1);
        }

        for (var column = 0; column < Eight; column++)
        {
            Butterfly8(block, column, Eight);
        }

        for (var index = 0; index < block.Length; index++)
        {
            block[index] = (block[index] + ResultRounding) >> ResultShift;
        }
    }

    /// <summary>Scales one value of the 4:2:2 chroma average levels.</summary>
    /// <param name="value">The transformed value.</param>
    /// <param name="quantiser">The quantiser parameter.</param>
    /// <param name="shift">The quantiser divided by 6.</param>
    /// <param name="scale">The level scale factor.</param>
    /// <returns>The scaled value.</returns>
    private static int Scale422(int value, int quantiser, int shift, int scale)
    {
        var product = value * scale;
        return quantiser >= Shift8x8Start ? product << (shift - Drop8x8) : (product + (1 << (Drop8x8 - 1 - shift))) >> (Drop8x8 - shift);
    }

    /// <summary>Applies the 4x4 Hadamard transform to a matrix in place.</summary>
    /// <param name="block">The 16 values in raster order.</param>
    private static void Hadamard4x4(Span<int> block)
    {
        for (var row = 0; row < Four; row++)
        {
            var offset = row * Four;
            var a = block[offset] + block[offset + 1];
            var b = block[offset] - block[offset + 1];
            var c = block[offset + Twice] + block[offset + Thrice];
            var d = block[offset + Twice] - block[offset + Thrice];
            block[offset] = a + c;
            block[offset + 1] = a - c;
            block[offset + Twice] = b - d;
            block[offset + Thrice] = b + d;
        }

        for (var column = 0; column < Four; column++)
        {
            var a = block[column] + block[Four + column];
            var b = block[column] - block[Four + column];
            var c = block[(Twice * Four) + column] + block[(Thrice * Four) + column];
            var d = block[(Twice * Four) + column] - block[(Thrice * Four) + column];
            block[column] = a + c;
            block[Four + column] = a - c;
            block[(Twice * Four) + column] = b - d;
            block[(Thrice * Four) + column] = b + d;
        }
    }

    /// <summary>Applies the one-dimensional inverse 4x4 transform to four values.</summary>
    /// <param name="values">The block.</param>
    /// <param name="start">The index of the first value.</param>
    /// <param name="step">The distance between the values.</param>
    private static void Butterfly4(Span<int> values, int start, int step)
    {
        var d0 = values[start];
        var d1 = values[start + step];
        var d2 = values[start + (Twice * step)];
        var d3 = values[start + (Thrice * step)];
        var e0 = d0 + d2;
        var e1 = d0 - d2;
        var e2 = (d1 >> 1) - d3;
        var e3 = d1 + (d3 >> 1);
        values[start] = e0 + e3;
        values[start + step] = e1 + e2;
        values[start + (Twice * step)] = e1 - e2;
        values[start + (Thrice * step)] = e0 - e3;
    }

    /// <summary>Applies the one-dimensional inverse 8x8 transform to eight values.</summary>
    /// <param name="values">The block.</param>
    /// <param name="start">The index of the first value.</param>
    /// <param name="step">The distance between the values.</param>
    private static void Butterfly8(Span<int> values, int start, int step)
    {
        var d0 = values[start];
        var d1 = values[start + step];
        var d2 = values[start + (Twice * step)];
        var d3 = values[start + (Thrice * step)];
        var d4 = values[start + (Fourfold * step)];
        var d5 = values[start + (Fivefold * step)];
        var d6 = values[start + (Sixfold * step)];
        var d7 = values[start + (Sevenfold * step)];
        var a0 = d0 + d4;
        var a4 = d0 - d4;
        var a2 = (d2 >> 1) - d6;
        var a6 = d2 + (d6 >> 1);
        var b0 = a0 + a6;
        var b2 = a4 + a2;
        var b4 = a4 - a2;
        var b6 = a0 - a6;
        var a1 = -d3 + d5 - d7 - (d7 >> 1);
        var a3 = d1 + d7 - d3 - (d3 >> 1);
        var a5 = -d1 + d7 + d5 + (d5 >> 1);
        var a7 = d3 + d5 + d1 + (d1 >> 1);
        var b1 = a1 + (a7 >> 2);
        var b7 = a7 - (a1 >> 2);
        var b3 = a3 + (a5 >> 2);
        var b5 = (a3 >> 2) - a5;
        values[start] = b0 + b7;
        values[start + step] = b2 + b5;
        values[start + (Twice * step)] = b4 + b3;
        values[start + (Thrice * step)] = b6 + b1;
        values[start + (Fourfold * step)] = b6 - b1;
        values[start + (Fivefold * step)] = b4 - b3;
        values[start + (Sixfold * step)] = b2 - b5;
        values[start + (Sevenfold * step)] = b0 - b7;
    }
}
