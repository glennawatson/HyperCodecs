// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks cropped discrete cosine transform strips and integer or fractional component sampling ratios.</summary>
public sealed class JpegDiscreteCosineTransformSamplingTests
{
    /// <summary>The unsigned eight-bit sample midpoint.</summary>
    private const int Midpoint = 128;

    /// <summary>The eight-bit frame precision.</summary>
    private const int Precision = 8;

    /// <summary>Compares strip-based reconstruction with direct reference-grid indexing.</summary>
    /// <param name="cancellationToken">Cancels sample reconstruction.</param>
    [Test]
    public void Write_GeneratedStrips_MatchesTheReferenceGrid(CancellationToken cancellationToken)
    {
        const int Cases = 200;
        const int MaximumDimension = 131;
        const int MaximumFactor = 4;
        var dimensions = Gen.Select(Gen.Int[1, MaximumDimension], Gen.Int[1, MaximumDimension], static (width, height) => new ImageSize(width, height));
        var sampling = Gen.Select(Gen.Int[1, MaximumFactor], Gen.Int[1, MaximumFactor], static (width, height) => new ImageSize(width, height));
        Gen.Select(dimensions, sampling, sampling, static (size, factors, maximum) => new Sample(size, factors, maximum))
            .Sample(sample => MatchesGrid(sample, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Assigns an exact unsigned average value to each component block and reconstructs the sample plane.</summary>
    /// <param name="sample">The generated sampling geometry.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    /// <returns>Whether the display grid selects the expected block at every coordinate.</returns>
    private static bool MatchesGrid(Sample sample, CancellationToken cancellationToken)
    {
        const int Block = JpegDiscreteCosineTransformOrder.Side;
        const int Area = JpegDiscreteCosineTransformOrder.Coefficients;
        var (size, requested, maximum) = sample;
        var factors = new ImageSize(Math.Min(requested.Width, maximum.Width), Math.Min(requested.Height, maximum.Height));
        var columns = Blocks(size.Width, factors.Width, maximum.Width);
        var rows = Blocks(size.Height, factors.Height, maximum.Height);
        var coefficients = new int[columns * rows * Area];
        for (var block = 0; block < columns * rows; block++)
        {
            coefficients[block * Area] = ((byte)block - Midpoint) * Block;
        }

        Span<ushort> table = stackalloc ushort[Area];
        table.Fill(1);
        ReadOnlySpan<JpegComponent> components = [new(1, factors, new(columns, rows), columns, 0, 0)];
        var header = new JpegHeader(size, Precision, 1, JpegColor.Gray, JpegMarker.StartOfFrame0, false, 0, 0, -1);
        var target = new byte[size.Width * size.Height];
        new JpegDiscreteCosineTransformPixels(coefficients, table, components, maximum, header).Write(target, default, cancellationToken);
        for (var y = 0; y < size.Height; y++)
        {
            var blockRow = y * factors.Height / maximum.Height / Block;
            for (var x = 0; x < size.Width; x++)
            {
                var blockColumn = x * factors.Width / maximum.Width / Block;
                if (target[(y * size.Width) + x] != (byte)((blockRow * columns) + blockColumn))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Computes the number of displayed blocks on one component axis.</summary>
    /// <param name="length">The reference-grid length in samples.</param>
    /// <param name="factor">The component's sampling factor.</param>
    /// <param name="maximum">The frame's largest sampling factor.</param>
    /// <returns>The number of coefficient blocks.</returns>
    private static int Blocks(int length, int factor, int maximum) =>
        ((length * factor) + (maximum * JpegDiscreteCosineTransformOrder.Side) - 1) / (maximum * JpegDiscreteCosineTransformOrder.Side);

    /// <summary>One generated geometry and sample factor set.</summary>
    /// <param name="Size">The common output dimensions.</param>
    /// <param name="Factors">The candidate component's sampling factors.</param>
    /// <param name="Maximum">The maximum frame factors.</param>
    private readonly record struct Sample(ImageSize Size, ImageSize Factors, ImageSize Maximum);
}
