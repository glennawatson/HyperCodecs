// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The average and detail conditioning bounds for one arithmetic table destination.</summary>
/// <param name="LowerDifferenceBound">The first leading magnitude bit classified as a small average difference.</param>
/// <param name="UpperDifferenceBound">The last leading magnitude bit classified as a small average difference.</param>
/// <param name="MagnitudeContextThreshold">The last zigzag position that uses the low detail magnitude contexts.</param>
internal readonly record struct JpegArithmeticCondition(int LowerDifferenceBound, int UpperDifferenceBound, int MagnitudeContextThreshold)
{
    /// <summary>The number of available average and detail table destinations in T.81 B.2.4.3.</summary>
    internal const int Destinations = 4;

    /// <summary>The default detail conditioning value Kx (T.81 F.1.4.4.2.1).</summary>
    private const int DefaultPivot = 5;

    /// <summary>Gets the scan conditioning defaults, with average L=0 and U=1.</summary>
    internal static JpegArithmeticCondition Default => new(0, 1, DefaultPivot);

    /// <summary>Updates the table destinations appearing in a DAC marker payload.</summary>
    /// <param name="payload">The consecutive pairs of table selectors and conditioning values.</param>
    /// <param name="table">The current values for all four table destinations.</param>
    /// <exception cref="InvalidDataException">A definition is truncated or its destination or bounds are invalid.</exception>
    internal static void Define(ReadOnlySpan<byte> payload, Span<JpegArithmeticCondition> table)
    {
        if (payload.IsEmpty || (payload.Length & 1) != 0)
        {
            throw new InvalidDataException("Invalid JPEG arithmetic conditioning segment length.");
        }

        for (var offset = 0; offset < payload.Length; offset += sizeof(ushort))
        {
            var selector = payload[offset];
            var destination = selector & JpegHeader.NibbleMask;
            var tableClass = selector >> JpegHeader.NibbleBits;
            if (destination >= Destinations || tableClass > 1)
            {
                throw new InvalidDataException("Invalid JPEG arithmetic conditioning table selector.");
            }

            var value = payload[offset + 1];
            table[destination] = tableClass == 0 ? DefineAverage(table[destination], value) : DefineDetail(table[destination], value);
        }
    }

    /// <summary>Translates the average conditioning exponents to comparable leading-bit values.</summary>
    /// <param name="condition">The current conditioning values for this destination.</param>
    /// <param name="value">The packed upper and lower average exponents.</param>
    /// <returns>The configuration with the new average bounds.</returns>
    /// <exception cref="InvalidDataException">The lower exponent exceeds the upper exponent.</exception>
    private static JpegArithmeticCondition DefineAverage(JpegArithmeticCondition condition, byte value)
    {
        var low = value & JpegHeader.NibbleMask;
        var high = value >> JpegHeader.NibbleBits;
        if (low > high)
        {
            throw new InvalidDataException("Invalid JPEG arithmetic DC conditioning range.");
        }

        return condition with { LowerDifferenceBound = (1 << low) >> 1, UpperDifferenceBound = (1 << high) >> 1 };
    }

    /// <summary>Sets the zigzag threshold for the detail magnitude contexts.</summary>
    /// <param name="condition">The current conditioning values for this destination.</param>
    /// <param name="value">The new spectral threshold.</param>
    /// <returns>The configuration with the new detail threshold.</returns>
    /// <exception cref="InvalidDataException">The threshold is outside the detail coefficient band.</exception>
    private static JpegArithmeticCondition DefineDetail(JpegArithmeticCondition condition, byte value) =>
        (uint)(value - 1) < JpegDiscreteCosineTransformOrder.Coefficients - 1
            ? condition with { MagnitudeContextThreshold = value }
            : throw new InvalidDataException("Invalid JPEG arithmetic AC conditioning threshold.");
}
