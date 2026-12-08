// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks the piecewise ICC tone functions and their binary representations.</summary>
public class IccCurveTests
{
    /// <summary>The offset of the parametric function number.</summary>
    private const int FunctionOffset = 8;

    /// <summary>The offset of the first coefficient in a parametric curve.</summary>
    private const int CoefficientsOffset = 12;

    /// <summary>The fixed-point divisor used by ICC signed 15.16 coefficients.</summary>
    private const double FixedPoint = 65_536.0;

    /// <summary>The function with an automatically calculated transition to zero.</summary>
    private const int AutomaticBorder = 1;

    /// <summary>The function with an automatically calculated transition to a constant.</summary>
    private const int AutomaticOffset = 2;

    /// <summary>The function with a linear segment below a given threshold.</summary>
    private const int LinearBorder = 3;

    /// <summary>Checks both sides of each ICC.1:2022 Table 68 function.</summary>
    /// <param name="function">The function number.</param>
    /// <param name="lowerExpected">The expected result for an input of one eighth.</param>
    /// <param name="upperExpected">The expected result for an input of three quarters.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments(0, 0.015625, 0.5625)]
    [Arguments(AutomaticBorder, 0.0, 0.25)]
    [Arguments(AutomaticOffset, 0.125, 0.375)]
    [Arguments(LinearBorder, 0.03125, 0.5625)]
    [Arguments(4, 0.09375, 0.6875)]
    public async Task Read_ParametricCurve_UsesBothSegments(int function, double lowerExpected, double upperExpected, CancellationToken cancellationToken)
    {
        const double Gamma = 2;
        const double Quarter = 0.25;
        const double Eighth = 0.125;
        const double Sixteenth = 0.0625;
        const double UpperInput = 0.75;
        ReadOnlySpan<double> coefficients = function switch
        {
            0 => [Gamma],
            AutomaticBorder => [Gamma, 1, -Quarter],
            AutomaticOffset => [Gamma, 1, -Quarter, Eighth],
            LinearBorder => [Gamma, 1, 0, Quarter, Quarter],
            _ => [Gamma, 1, 0, Quarter, Quarter, Eighth, Sixteenth],
        };
        var curve = IccCurveReader.Read(BuildParametricCurve((ushort)function, coefficients), cancellationToken);
        var lower = curve.Evaluate(Eighth);
        var upper = curve.Evaluate(UpperInput);

        await Assert.That(lower).IsEqualTo(lowerExpected);
        await Assert.That(upper).IsEqualTo(upperExpected);
    }

    /// <summary>Checks unsigned 8.8 gamma decoding separately from signed parametric coefficients.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The asynchronous assertion.</returns>
    [Test]
    public async Task Read_LegacyGammaCurve_UsesUnsignedEightEight(CancellationToken cancellationToken)
    {
        const double Input = 0.5;
        const double Output = 0.25;

        // "curv", reserved word, one entry, gamma 2.0 in unsigned 8.8.
        ReadOnlySpan<byte> data = [0x63, 0x75, 0x72, 0x76, 0, 0, 0, 0, 0, 0, 0, 1, 0x02, 0];
        var actual = IccCurveReader.Read(data, cancellationToken).Evaluate(Input);
        await Assert.That(actual).IsEqualTo(Output);
    }

    /// <summary>Encodes the function number and signed 15.16 parameters from the ICC tag layout.</summary>
    /// <param name="function">The parametric function number.</param>
    /// <param name="coefficients">The coefficients in ICC order.</param>
    /// <returns>The raw curve tag element.</returns>
    private static byte[] BuildParametricCurve(ushort function, ReadOnlySpan<double> coefficients)
    {
        var data = new byte[CoefficientsOffset + (coefficients.Length * sizeof(int))];
        "para"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(FunctionOffset), function);
        for (var index = 0; index < coefficients.Length; index++)
        {
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(CoefficientsOffset + (index * sizeof(int))), (int)(coefficients[index] * FixedPoint));
        }

        return data;
    }
}
