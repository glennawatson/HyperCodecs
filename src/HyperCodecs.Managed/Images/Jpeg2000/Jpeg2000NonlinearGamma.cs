// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The normalized coefficients shared by the forward and reverse gamma curves.</summary>
/// <param name="Exponent">The power-law exponent.</param>
/// <param name="Slope">The slope of the linear toe.</param>
/// <param name="Threshold">The end of the linear toe in the coded domain.</param>
/// <param name="Coefficient">The multiplier of the power-law region.</param>
/// <param name="Offset">The offset subtracted from the power-law region.</param>
internal readonly record struct Jpeg2000NonlinearGamma(double Exponent, double Slope, double Threshold, double Coefficient, double Offset)
{
    /// <summary>The complete gamma payload length after the marker prefix.</summary>
    internal const int Length = CoefficientBytes * 5;

    /// <summary>The width of one encoded coefficient.</summary>
    private const int CoefficientBytes = sizeof(byte) + sizeof(ushort);

    /// <summary>Reads the five normalized coefficients from Table A.45.</summary>
    /// <param name="parameters">The complete gamma payload.</param>
    /// <returns>The decoded coefficients.</returns>
    internal static Jpeg2000NonlinearGamma Read(ReadOnlySpan<byte> parameters)
    {
        const int ThresholdOffset = CoefficientBytes * 2;
        const int CoefficientOffset = CoefficientBytes * 3;
        const int OffsetOffset = CoefficientBytes * 4;
        return new(
            ReadFixedPoint(parameters),
            ReadFixedPoint(parameters[CoefficientBytes..]),
            ReadFixedPoint(parameters[ThresholdOffset..]),
            ReadFixedPoint(parameters[CoefficientOffset..]),
            ReadFixedPoint(parameters[OffsetOffset..]));
    }

    /// <summary>Reads an eight-bit integer and a sixteen-bit fraction with denominator 65535.</summary>
    /// <param name="bytes">The bytes starting at the coefficient.</param>
    /// <returns>The normalized value.</returns>
    private static double ReadFixedPoint(ReadOnlySpan<byte> bytes) => bytes[0] + ((double)BinaryPrimitives.ReadUInt16BigEndian(bytes[1..]) / ushort.MaxValue);
}
