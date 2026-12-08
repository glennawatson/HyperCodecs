// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Reads the curve types used by ICC matrix and grayscale profiles.</summary>
internal static class IccCurveReader
{
    /// <summary>The type signature for a sampled curve or a legacy gamma.</summary>
    private const uint Curve = 0x63757276;

    /// <summary>The type signature for a parametric curve.</summary>
    private const uint ParametricCurve = 0x70617261;

    /// <summary>The offset of the entry count or parametric function selector.</summary>
    private const int ControlOffset = 8;

    /// <summary>The start of the curve values after the common layout fields.</summary>
    private const int ValuesOffset = 12;

    /// <summary>The integral divisor of an unsigned 8.8 fixed-point gamma.</summary>
    private const int LegacyGammaScale = 256;

    /// <summary>The largest parametric function's coefficient count.</summary>
    private const int MaximumParameters = 7;

    /// <summary>Reads either a sampled curve or a parametric function from a TRC tag.</summary>
    /// <param name="data">The complete curve tag element.</param>
    /// <param name="cancellationToken">Cancels curve validation.</param>
    /// <returns>The validated tone response curve.</returns>
    /// <exception cref="InvalidDataException">The tone curve header or coefficients are malformed.</exception>
    /// <exception cref="NotSupportedException">The tone curve type or function is not supported.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IccToneCurve Read(ReadOnlySpan<byte> data, CancellationToken cancellationToken) => ReadDefinition(data, 0, cancellationToken, out _).Borrow(data);

    /// <summary>Validates an embedded curve and measures it before any alignment padding.</summary>
    /// <param name="tag">The bounding tag or stage prefix.</param>
    /// <param name="offset">The position of this curve in the tag.</param>
    /// <param name="cancellationToken">Cancels curve validation.</param>
    /// <param name="length">The unpadded byte length of the curve element.</param>
    /// <returns>The reusable curve description.</returns>
    /// <exception cref="InvalidDataException">The tone curve header or coefficients are malformed.</exception>
    /// <exception cref="NotSupportedException">The tone curve type or function is not supported.</exception>
    internal static IccCurveDefinition ReadDefinition(ReadOnlySpan<byte> tag, int offset, CancellationToken cancellationToken, out int length)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if ((uint)offset > (uint)tag.Length || tag.Length - offset < ValuesOffset)
        {
            throw new InvalidDataException("The ICC tone curve header is truncated.");
        }

        var data = tag[offset..];
        if (BinaryPrimitives.ReadUInt32BigEndian(data[sizeof(uint)..]) != 0)
        {
            throw new InvalidDataException("The ICC tone curve header is malformed.");
        }

        return BinaryPrimitives.ReadUInt32BigEndian(data) switch
        {
            Curve => ReadCurve(data, offset, out length),
            ParametricCurve => ReadParametricCurve(data, out length),
            _ => throw new NotSupportedException("The ICC tone curve type is not supported."),
        };
    }

    /// <summary>Reads the ICC signed 15.16 encoding shared by XYZ and parametric curve tags.</summary>
    /// <param name="data">At least four bytes containing a signed 15.16 number.</param>
    /// <returns>The decoded value.</returns>
    internal static double ReadFixedPoint(ReadOnlySpan<byte> data) =>
        BinaryPrimitives.ReadInt32BigEndian(data) / (ushort.MaxValue + 1.0);

    /// <summary>Reads the identity, one-exponent, or tabulated form of curveType.</summary>
    /// <param name="data">The validated tag header followed by curve values.</param>
    /// <param name="offset">The position of the curve header in the source tag.</param>
    /// <param name="length">The unpadded length of the element.</param>
    /// <returns>The tone curve described by the tag.</returns>
    /// <exception cref="InvalidDataException">The sample table is truncated or its exponent is invalid.</exception>
    private static IccCurveDefinition ReadCurve(ReadOnlySpan<byte> data, int offset, out int length)
    {
        var count = BinaryPrimitives.ReadUInt32BigEndian(data[ControlOffset..]);
        var values = data[ValuesOffset..];
        if (count > values.Length / sizeof(ushort))
        {
            throw new InvalidDataException("The ICC curve sample table is truncated.");
        }

        var sampleBytes = (int)count * sizeof(ushort);
        length = ValuesOffset + sampleBytes;
        return count switch
        {
            0 => FromGamma(LegacyGammaScale),
            1 => FromGamma(BinaryPrimitives.ReadUInt16BigEndian(values)),
            _ => new(offset + ValuesOffset, sampleBytes, default),
        };
    }

    /// <summary>Reads the coefficients of a parametricCurveType function.</summary>
    /// <param name="data">The validated tag header followed by coefficients.</param>
    /// <param name="length">The unpadded length of the element.</param>
    /// <returns>The tone curve described by the tag.</returns>
    /// <exception cref="InvalidDataException">The parametric curve parameters are malformed.</exception>
    /// <exception cref="NotSupportedException">The parametric function is not supported.</exception>
    private static IccCurveDefinition ReadParametricCurve(ReadOnlySpan<byte> data, out int length)
    {
        var function = BinaryPrimitives.ReadUInt16BigEndian(data[ControlOffset..]);
        var count = GetParameterCount(function);
        var values = data[ValuesOffset..];
        if (count > values.Length / sizeof(int) || BinaryPrimitives.ReadUInt16BigEndian(data[(ControlOffset + sizeof(ushort))..]) != 0)
        {
            throw new InvalidDataException("The ICC parametric curve parameters are malformed.");
        }

        Span<double> parameters = stackalloc double[MaximumParameters];
        for (var index = 0; index < count; index++)
        {
            parameters[index] = ReadFixedPoint(values[(index * sizeof(int))..]);
        }

        length = ValuesOffset + (count * sizeof(int));
        return new(0, 0, GetPowerCurve(function, parameters));
    }

    /// <summary>Maps the ICC function identifier to its coefficient count.</summary>
    /// <param name="function">The unsigned function selector.</param>
    /// <returns>The number of encoded coefficients.</returns>
    /// <exception cref="NotSupportedException">The parametric function is not supported.</exception>
    private static int GetParameterCount(ushort function)
    {
        const int FirstPiecewiseFunction = 2;
        const int LinearJoinFunction = 3;
        const int OffsetJoinFunction = 4;
        const int AutomaticBorderParameters = 3;
        const int AutomaticOffsetParameters = 4;
        const int LinearJoinParameters = 5;
        return function switch
        {
            0 => 1,
            1 => AutomaticBorderParameters,
            FirstPiecewiseFunction => AutomaticOffsetParameters,
            LinearJoinFunction => LinearJoinParameters,
            OffsetJoinFunction => MaximumParameters,
            _ => throw new NotSupportedException("The ICC parametric curve function is not supported."),
        };
    }

    /// <summary>Reduces the five ICC functions to one piecewise representation.</summary>
    /// <param name="function">The validated function selector.</param>
    /// <param name="parameters">All coefficients consumed by the selected function.</param>
    /// <returns>The validated piecewise function.</returns>
    private static IccPowerCurve GetPowerCurve(ushort function, ReadOnlySpan<double> parameters)
    {
        const int ScaleOffset = 1;
        const int PowerBaseOffset = 2;
        const int LinearScaleOffset = 3;
        const int BorderOffset = 4;
        const int PowerSegmentOffset = 5;
        const int LinearSegmentOffset = 6;
        const int AutomaticOffsetFunction = 2;
        const int LinearJoinFunction = 3;

        var power = function switch
        {
            0 => new(parameters[0], 1, 0, 0, 0, 0, 0),
            1 => WithAutomaticBorder(parameters[0], parameters[ScaleOffset], parameters[PowerBaseOffset], 0),
            AutomaticOffsetFunction => WithAutomaticBorder(parameters[0], parameters[ScaleOffset], parameters[PowerBaseOffset], parameters[LinearScaleOffset]),
            LinearJoinFunction => new(parameters[0], parameters[ScaleOffset], parameters[PowerBaseOffset], parameters[BorderOffset], parameters[LinearScaleOffset], 0, 0),
            _ => new(
                parameters[0],
                parameters[ScaleOffset],
                parameters[PowerBaseOffset],
                parameters[BorderOffset],
                parameters[LinearScaleOffset],
                parameters[LinearSegmentOffset],
                parameters[PowerSegmentOffset]),
        };

        power.Validate(function is 1 or AutomaticOffsetFunction);
        return power;
    }

    /// <summary>Computes the threshold for the functions with a continuous constant segment.</summary>
    /// <param name="gamma">The power exponent.</param>
    /// <param name="scale">The power base's input coefficient.</param>
    /// <param name="offset">The power base's offset.</param>
    /// <param name="verticalOffset">The constant segment's value and the power segment's output offset.</param>
    /// <returns>The piecewise function arranged around the zero of the power base.</returns>
    /// <exception cref="InvalidDataException">The scale is zero, leaving the breakpoint undefined.</exception>
    private static IccPowerCurve WithAutomaticBorder(double gamma, double scale, double offset, double verticalOffset)
    {
        if (scale == 0)
        {
            throw new InvalidDataException("The ICC parametric curve has an undefined breakpoint.");
        }

        return new(gamma, scale, offset, -offset / scale, 0, verticalOffset, verticalOffset);
    }

    /// <summary>Creates and validates the simple x-to-the-power-of-gamma function.</summary>
    /// <param name="encoded">The exponent encoded in unsigned 8.8 fixed point.</param>
    /// <returns>The tone curve with no sampled values.</returns>
    private static IccCurveDefinition FromGamma(ushort encoded)
    {
        IccPowerCurve power = new(encoded / (double)LegacyGammaScale, 1, 0, 0, 0, 0, 0);
        power.Validate(automaticBorder: false);
        return new(0, encoded == LegacyGammaScale ? -1 : 0, power);
    }
}
