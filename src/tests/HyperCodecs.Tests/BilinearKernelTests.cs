// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that the scalar bilinear kernels agree with the vector kernels.</summary>
public sealed class BilinearKernelTests
{
    /// <summary>The number of input pixels in a row.</summary>
    private const int InputWidth = 11;

    /// <summary>The number of output pixels in a row.</summary>
    private const int OutputWidth = 19;

    /// <summary>The seed of the pixel generator.</summary>
    private const int Seed = 0x2B17;

    /// <summary>The largest accepted difference between the kernels, from rounding.</summary>
    private const int Tolerance = 1;

    /// <summary>The weight of the second input row.</summary>
    private const float Vertical = 0.375F;

    /// <summary>Compares the scalar and vector colour kernels, with and without straight alpha.</summary>
    /// <param name="straightAlpha">Whether colour is weighted by alpha.</param>
    /// <param name="transparent">Whether the rows are fully transparent.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task Write_ColorRows_ScalarMatchesVector(bool straightAlpha, bool transparent)
    {
        var random = new SeededRandom(Seed);
        var top = new byte[InputWidth * ImageSize.PixelBytes];
        var bottom = new byte[InputWidth * ImageSize.PixelBytes];
        random.NextBytes(top);
        random.NextBytes(bottom);
        if (transparent)
        {
            for (var alpha = ImageSize.PixelBytes - 1; alpha < top.Length; alpha += ImageSize.PixelBytes)
            {
                top[alpha] = 0;
                bottom[alpha] = 0;
            }
        }

        var columns = Columns();
        var scalar = new byte[OutputWidth * ImageSize.PixelBytes];
        var vector = new byte[scalar.Length];
        BilinearColor.Write(top, bottom, columns, scalar, Vertical, straightAlpha, vectorize: false);
        BilinearColor.Write(top, bottom, columns, vector, Vertical, straightAlpha, vectorize: true);
        await Assert.That(MaximumDifference(scalar, vector)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Compares the scalar and vector gray kernels.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_GrayRows_ScalarMatchesVector()
    {
        var random = new SeededRandom(Seed);
        var top = new byte[InputWidth];
        var bottom = new byte[InputWidth];
        random.NextBytes(top);
        random.NextBytes(bottom);
        var columns = Columns();
        var scalar = new byte[OutputWidth];
        var vector = new byte[OutputWidth];
        BilinearGray.Write(top, bottom, columns, scalar, Vertical, vectorize: false);
        BilinearGray.Write(top, bottom, columns, vector, Vertical, vectorize: true);
        await Assert.That(MaximumDifference(scalar, vector)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Builds the column contributors for the test widths.</summary>
    /// <returns>One contributor pair per output column.</returns>
    private static BilinearSample[] Columns()
    {
        var columns = new BilinearSample[OutputWidth];
        for (var column = 0; column < columns.Length; column++)
        {
            columns[column] = BilinearSample.Locate(column, InputWidth, OutputWidth);
        }

        return columns;
    }

    /// <summary>Finds the largest absolute byte difference.</summary>
    /// <param name="left">The first buffer.</param>
    /// <param name="right">The second buffer.</param>
    /// <returns>The largest difference.</returns>
    private static int MaximumDifference(byte[] left, byte[] right)
    {
        var largest = 0;
        for (var index = 0; index < left.Length; index++)
        {
            largest = Math.Max(largest, Math.Abs(left[index] - right[index]));
        }

        return largest;
    }
}
