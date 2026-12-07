// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Represents the common piecewise form of ICC parametric curve functions 0 to 4.</summary>
/// <param name="Gamma">The exponent of the power segment.</param>
/// <param name="Scale">The scale applied inside the power.</param>
/// <param name="Offset">The offset applied inside the power.</param>
/// <param name="Border">The first input handled by the power segment.</param>
/// <param name="LinearScale">The scale of the linear segment.</param>
/// <param name="LinearOffset">The offset of the linear segment.</param>
/// <param name="PowerOffset">The offset applied after raising to the exponent.</param>
internal readonly record struct IccPowerCurve(
    double Gamma,
    double Scale,
    double Offset,
    double Border,
    double LinearScale,
    double LinearOffset,
    double PowerOffset)
{
    /// <summary>Half the smallest encoded gamma step, including for 15.16 curves.</summary>
    private const double GammaTolerance = 0.5 / 65_536.0;

    /// <summary>Evaluates the curve and clips the result to the ICC unit range.</summary>
    /// <param name="input">A normalized device sample.</param>
    /// <returns>The normalized linear-light sample.</returns>
    internal double Evaluate(double input)
    {
        if (input < Border)
        {
            return Math.Clamp((LinearScale * input) + LinearOffset, 0, 1);
        }

        // Validation establishes a nonnegative base; roundoff at −b/a can make it slightly negative.
        var basis = Math.Max(0, (Scale * input) + Offset);
        const double Squared = 2;
        var power = Gamma switch
        {
            Squared => basis * basis,
            _ when Math.Abs(Gamma - 1) < GammaTolerance => basis,
            _ => Math.Pow(basis, Gamma),
        };
        return Math.Clamp(power + PowerOffset, 0, 1);
    }

    /// <summary>Rejects a power segment that is undefined at any device input.</summary>
    /// <param name="automaticBorder">Whether the breakpoint is calculated from the zero of the base.</param>
    /// <exception cref="InvalidDataException">The exponent or power base lies outside its domain.</exception>
    internal void Validate(bool automaticBorder)
    {
        if (Gamma <= 0)
        {
            throw new InvalidDataException("The ICC curve exponent must be positive.");
        }

        if (Border > 1)
        {
            return;
        }

        var start = automaticBorder && Border >= 0 ? 0 : (Scale * Math.Max(Border, 0)) + Offset;
        if (start < 0 || Scale + Offset < 0)
        {
            throw new InvalidDataException("The ICC curve has a negative power base in its domain.");
        }
    }
}
