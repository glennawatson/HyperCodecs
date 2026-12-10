// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>Evaluates the resampling curves.</summary>
internal static class ResampleKernels
{
    /// <summary>The reach of the box curve.</summary>
    private const double BoxRadius = 0.5;

    /// <summary>The reach of the cubic curves.</summary>
    private const double CubicRadius = 2;

    /// <summary>The reach of the Lanczos curve, and the width of its window.</summary>
    private const double LanczosRadius = 3;

    /// <summary>Mitchell and Netravali's B and C.</summary>
    private const double MitchellTerm = 1.0 / 3.0;

    /// <summary>Keys's cubic as a Mitchell-Netravali C, with B = 0.</summary>
    private const double CatmullRomC = 0.5;

    /// <summary>The divisor that scales the Mitchell-Netravali polynomials.</summary>
    private const double CubicScale = 6;

    /// <summary>Gives how far from its centre a curve has weight.</summary>
    /// <param name="kernel">The curve.</param>
    /// <returns>The reach in source pixels, before scaling for reduction.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The curve is unknown.</exception>
    internal static double Radius(ImageResampleKernel kernel) =>
        kernel switch
        {
            ImageResampleKernel.Box => BoxRadius,
            ImageResampleKernel.Triangle => 1,
            ImageResampleKernel.CatmullRom or ImageResampleKernel.Mitchell => CubicRadius,
            ImageResampleKernel.Lanczos3 => LanczosRadius,
            _ => throw new ArgumentOutOfRangeException(nameof(kernel), kernel, "The resampling curve is not known."),
        };

    /// <summary>Evaluates a curve.</summary>
    /// <param name="kernel">The curve.</param>
    /// <param name="distance">The distance from the centre in curve units.</param>
    /// <returns>The weight, before normalising.</returns>
    internal static double Weight(ImageResampleKernel kernel, double distance)
    {
        var x = Math.Abs(distance);
        return kernel switch
        {
            ImageResampleKernel.Box => x < BoxRadius ? 1 : 0,
            ImageResampleKernel.Triangle => Math.Max(0, 1 - x),
            ImageResampleKernel.CatmullRom => Cubic(x, 0, CatmullRomC),
            ImageResampleKernel.Mitchell => Cubic(x, MitchellTerm, MitchellTerm),
            _ => x < LanczosRadius ? Sinc(x) * Sinc(x / LanczosRadius) : 0,
        };
    }

    /// <summary>Evaluates the Mitchell-Netravali family of cubics.</summary>
    /// <param name="x">The distance, not negative.</param>
    /// <param name="b">The B term.</param>
    /// <param name="c">The C term.</param>
    /// <returns>The weight.</returns>
    private static double Cubic(double x, double b, double c)
    {
        const double Twelve = 12;
        const double Nine = 9;
        const double Eighteen = 18;
        const double Thirty = 30;
        const double FortyEight = 48;
        const double TwentyFour = 24;
        const double Eight = 8;
        var squared = x * x;
        var cubed = squared * x;
        if (x < 1)
        {
            var cubeTerm = Twelve - (Nine * b) - (CubicScale * c);
            var squareTerm = -Eighteen + (Twelve * b) + (CubicScale * c);
            return ((cubeTerm * cubed) + (squareTerm * squared) + CubicScale - b - b) / CubicScale;
        }

        return x >= CubicRadius
            ? 0
            : (((-b - (CubicScale * c)) * cubed)
                + (((CubicScale * b) + (Thirty * c)) * squared)
                + (((-Twelve * b) - (FortyEight * c)) * x)
                + (Eight * b)
                + (TwentyFour * c)) / CubicScale;
    }

    /// <summary>Evaluates the normalised sinc, sin(πx) / (πx).</summary>
    /// <param name="x">The argument.</param>
    /// <returns>The sinc, 1 at zero.</returns>
    private static double Sinc(double x)
    {
        if (x == 0)
        {
            return 1;
        }

        var angle = Math.PI * x;
        return Math.Sin(angle) / angle;
    }
}
