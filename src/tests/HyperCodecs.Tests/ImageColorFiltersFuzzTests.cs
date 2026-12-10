// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>
/// Checks every colour filter against the matrix the W3C Filter Effects specification prints for it (the feColorMatrix forms of
/// saturate, hueRotate, grayscale and sepia, and the component transfer forms of brightness, contrast, invert and opacity).
/// </summary>
public sealed class ImageColorFiltersFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 2_000;

    /// <summary>The largest generated amount; amounts above 1 check the clamping of grayscale, sepia, invert and opacity.</summary>
    private const float MostAmount = 4;

    /// <summary>The largest generated rotation in degrees either way.</summary>
    private const float MostDegrees = 720;

    /// <summary>The largest relative difference allowed between a single-precision entry and the specification value.</summary>
    private const double Tolerance = 1e-5;

    /// <summary>The degrees in a half turn.</summary>
    private const double HalfTurn = 180;

    /// <summary>Middle grey, the pivot of contrast.</summary>
    private const double Middle = 0.5;

    /// <summary>The entries in the colour part of a matrix: three rows of red, green and blue weights.</summary>
    private const int Entries = 9;

    /// <summary>The entries in a row.</summary>
    private const int RowLength = 3;

    /// <summary>The luminance weights the specification's saturate and hueRotate matrices start from, row by row.</summary>
    private static readonly double[] LumaBase = [0.213, 0.715, 0.072, 0.213, 0.715, 0.072, 0.213, 0.715, 0.072];

    /// <summary>What the saturate amount, and the hueRotate cosine, multiplies.</summary>
    private static readonly double[] LumaSlope = [0.787, -0.715, -0.072, -0.213, 0.285, -0.072, -0.213, -0.715, 0.928];

    /// <summary>What the hueRotate sine multiplies.</summary>
    private static readonly double[] HueSine = [-0.213, -0.715, 0.928, 0.143, 0.140, -0.283, -0.787, 0.715, 0.072];

    /// <summary>The Rec. 709 weights the specification's grayscale matrix starts from.</summary>
    private static readonly double[] GrayBase = [0.2126, 0.7152, 0.0722, 0.2126, 0.7152, 0.0722, 0.2126, 0.7152, 0.0722];

    /// <summary>What one minus the grayscale amount multiplies.</summary>
    private static readonly double[] GraySlope = [0.7874, -0.7152, -0.0722, -0.2126, 0.2848, -0.0722, -0.2126, -0.7152, 0.9278];

    /// <summary>The weights the specification's sepia matrix starts from.</summary>
    private static readonly double[] SepiaBase = [0.393, 0.769, 0.189, 0.349, 0.686, 0.168, 0.272, 0.534, 0.131];

    /// <summary>What one minus the sepia amount multiplies.</summary>
    private static readonly double[] SepiaSlope = [0.607, -0.769, -0.189, -0.349, 0.314, -0.168, -0.272, -0.534, 0.869];

    /// <summary>The identity's weights, which the diagonal forms scale.</summary>
    private static readonly double[] Unit = [1, 0, 0, 0, 1, 0, 0, 0, 1];

    /// <summary>No weights, for the diagonal forms' base.</summary>
    private static readonly double[] None = new double[Entries];

    /// <summary>Checks brightness, contrast, saturate, grayscale, sepia, invert and opacity match the specification.</summary>
    [Test]
    public void Filters_GeneratedAmounts_MatchTheSpecification() =>
        Gen.Float[0, MostAmount].Sample(Amounts, seed: "8xDt5Ua2iV0j", iter: Cases, threads: 1);

    /// <summary>Checks hue rotation matches the specification for generated angles.</summary>
    [Test]
    public void HueRotate_GeneratedAngles_MatchTheSpecification() =>
        Gen.Float[-MostDegrees, MostDegrees].Sample(HueMatches, seed: "9yEu6Vb3jW1k", iter: Cases, threads: 1);

    /// <summary>Compares every amount-driven filter.</summary>
    /// <param name="amount">The generated amount.</param>
    /// <returns>Whether all match.</returns>
    private static bool Amounts(float amount)
    {
        double a = amount;
        var clamped = Math.Min(a, 1);
        var rest = 1 - clamped;
        return Same(ImageColorFilters.Brightness(amount), new(None, Unit, a, 0, 1))
            && Same(ImageColorFilters.Contrast(amount), new(None, Unit, a, Middle - (Middle * a), 1))
            && Same(ImageColorFilters.Saturation(amount), new(LumaBase, LumaSlope, a, 0, 1))
            && Same(ImageColorFilters.Grayscale(amount), new(GrayBase, GraySlope, rest, 0, 1))
            && Same(ImageColorFilters.Sepia(amount), new(SepiaBase, SepiaSlope, rest, 0, 1))
            && Same(ImageColorFilters.Invert(amount), new(None, Unit, 1 - clamped - clamped, clamped, 1))
            && Same(ImageColorFilters.Opacity(amount), new(None, Unit, 1, 0, clamped));
    }

    /// <summary>Compares a hue rotation with the specification's matrix: luminance base, plus cosine and sine terms.</summary>
    /// <param name="degrees">The generated angle.</param>
    /// <returns>Whether it matches.</returns>
    private static bool HueMatches(float degrees)
    {
        var radians = degrees * Math.PI / HalfTurn;
        var sine = Math.Sin(radians);
        var withSine = new double[Entries];
        for (var entry = 0; entry < Entries; entry++)
        {
            withSine[entry] = LumaBase[entry] + (sine * HueSine[entry]);
        }

        return Same(ImageColorFilters.HueRotate(degrees), new(withSine, LumaSlope, Math.Cos(radians), 0, 1));
    }

    /// <summary>Compares a matrix with the specification's form of it.</summary>
    /// <param name="matrix">The matrix.</param>
    /// <param name="expected">The specification's form.</param>
    /// <returns>Whether every entry is within the tolerance.</returns>
    private static bool Same(in ImageColorMatrix matrix, SpecificationMatrix expected)
    {
        ImageColorRow[] rows = [matrix.Red, matrix.Green, matrix.Blue];
        for (var row = 0; row < rows.Length; row++)
        {
            var at = row * RowLength;
            if (!Close(rows[row].Red, expected.Weight(at))
                || !Close(rows[row].Green, expected.Weight(at + 1))
                || !Close(rows[row].Blue, expected.Weight(at + RowLength - 1))
                || !Close(rows[row].Offset, expected.Offset))
            {
                return false;
            }
        }

        return Close(matrix.Alpha, expected.Alpha);
    }

    /// <summary>Checks an entry is within the relative tolerance of the expected value.</summary>
    /// <param name="actual">The entry.</param>
    /// <param name="expected">The expected value.</param>
    /// <returns>Whether it is close enough.</returns>
    private static bool Close(float actual, double expected) => Math.Abs(actual - expected) <= Tolerance * Math.Max(1, Math.Abs(expected));

    /// <summary>A colour matrix in the specification's form: each weight is a base plus a factor times a slope.</summary>
    /// <param name="Base">The base weights, row by row.</param>
    /// <param name="Slope">The weights the factor multiplies.</param>
    /// <param name="Factor">The factor.</param>
    /// <param name="Offset">The offset added to every colour channel.</param>
    /// <param name="Alpha">The scale applied to alpha.</param>
    private sealed record SpecificationMatrix(double[] Base, double[] Slope, double Factor, double Offset, double Alpha)
    {
        /// <summary>Gets one weight.</summary>
        /// <param name="entry">The entry, row by row.</param>
        /// <returns>The weight.</returns>
        public double Weight(int entry) => Base[entry] + (Factor * Slope[entry]);
    }
}
