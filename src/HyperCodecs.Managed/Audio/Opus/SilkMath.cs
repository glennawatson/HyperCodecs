// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Opus;

/// <summary>
/// The fixed-point arithmetic of the SILK layer (RFC 6716 section 4.2). SILK is specified in integers, and the decoder's output has to
/// agree bit for bit with the reference, so these helpers do the same rounding and wrapping as the reference macros.
/// </summary>
internal static class SilkMath
{
    /// <summary>The bits in the half of a 32 bit number that the multiply-by-16-bit operations work on.</summary>
    private const int HalfBits = 16;

    /// <summary>The fractional bits of the inverse of a number.</summary>
    private const int InverseBits = 29;

    /// <summary>The largest 32 bit number divided by four, the numerator of the first inverse estimate.</summary>
    private const int InverseNumerator = int.MaxValue >> 2;

    /// <summary>The fractional bits an exact inverse is computed in.</summary>
    private const int FullInverseBits = 61;

    /// <summary>The bits the residual of an inverse is scaled by.</summary>
    private const int ResidualShift = 3;

    /// <summary>The bits of the number the square root estimate takes its fraction from.</summary>
    private const int SquareRootFractionShift = 24;

    /// <summary>The mask of the 7 fraction bits.</summary>
    private const int SquareRootFractionMask = 0x7F;

    /// <summary>The square root of one in Q15.</summary>
    private const int SquareRootOne = 32_768;

    /// <summary>The bits in a 32 bit number.</summary>
    private const int WordBits = 32;

    /// <summary>The square root of two in Q15.</summary>
    private const int SquareRootTwo = 46_214;

    /// <summary>The slope that corrects the square root estimate across a fraction.</summary>
    private const int SquareRootSlope = 213;

    /// <summary>The multiplier of the pseudo random number generator.</summary>
    private const int RandomMultiplier = 196_314_165;

    /// <summary>The increment of the pseudo random number generator.</summary>
    private const int RandomIncrement = 907_633_515;

    /// <summary>The largest log value the exponential accepts before it saturates, in Q7.</summary>
    private const int LogarithmCeiling = 3967;

    /// <summary>The bits of the fraction of a log value.</summary>
    private const int LogarithmFractionBits = 7;

    /// <summary>The mask of the fraction of a log value.</summary>
    private const int LogarithmFractionMask = 0x7F;

    /// <summary>The log value below which the exponential uses its larger shift.</summary>
    private const int LogarithmKnee = 2048;

    /// <summary>The slope of the parabola that corrects the exponential between integers.</summary>
    private const int LogarithmParabola = -174;

    /// <summary>The 16 bit signed limit.</summary>
    private const int Short16Maximum = short.MaxValue;

    /// <summary>Multiplies a 32 bit number by the low 16 bits of another, and shifts the 48 bit result down by 16.</summary>
    /// <param name="first">The 32 bit number.</param>
    /// <param name="second">The number whose low 16 bits are the multiplier.</param>
    /// <returns>The product, rounded towards negative infinity.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int MultiplyWordBottom(int first, int second) => (int)(((long)first * (short)second) >> HalfBits);

    /// <summary>Adds the result of <see cref="MultiplyWordBottom"/> to a number.</summary>
    /// <param name="first">The number to add to.</param>
    /// <param name="second">The 32 bit number.</param>
    /// <param name="third">The number whose low 16 bits are the multiplier.</param>
    /// <returns>The sum.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int MultiplyAddWordBottom(int first, int second, int third) => unchecked(first + MultiplyWordBottom(second, third));

    /// <summary>Multiplies two 32 bit numbers and shifts the product down by 16, the way the reference does it in two parts.</summary>
    /// <param name="first">The first number.</param>
    /// <param name="second">The second number.</param>
    /// <returns>The product.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int MultiplyWord(int first, int second) => unchecked(MultiplyWordBottom(first, second) + (first * RoundShift(second, HalfBits)));

    /// <summary>Adds the result of <see cref="MultiplyWord"/> to a number, with the reference's rounding.</summary>
    /// <param name="first">The number to add to.</param>
    /// <param name="second">The first number.</param>
    /// <param name="third">The second number.</param>
    /// <returns>The sum.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int MultiplyAddWord(int first, int second, int third) => unchecked(MultiplyAddWordBottom(first, second, third) + (second * RoundShift(third, HalfBits)));

    /// <summary>Multiplies the low 16 bits of two numbers.</summary>
    /// <param name="first">The first number.</param>
    /// <param name="second">The second number.</param>
    /// <returns>The product.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int MultiplyBottoms(int first, int second) => (short)first * (short)second;

    /// <summary>Adds the product of the low 16 bits of two numbers to a number.</summary>
    /// <param name="first">The number to add to.</param>
    /// <param name="second">The first number.</param>
    /// <param name="third">The second number.</param>
    /// <returns>The sum.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int MultiplyAddBottoms(int first, int second, int third) => unchecked(first + ((short)second * (short)third));

    /// <summary>Multiplies two 32 bit numbers and keeps the top 32 bits of the 64 bit product.</summary>
    /// <param name="first">The first number.</param>
    /// <param name="second">The second number.</param>
    /// <returns>The high part of the product.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int MultiplyHigh(int first, int second) => (int)(((long)first * second) >> 32);

    /// <summary>Limits a number to the range of a 16 bit signed number.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The limited number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Saturate16(int value) => Math.Clamp(value, short.MinValue, Short16Maximum);

    /// <summary>Limits a number to a range whose ends may be given in either order.</summary>
    /// <param name="value">The number.</param>
    /// <param name="limit1">One end of the range.</param>
    /// <param name="limit2">The other end of the range.</param>
    /// <returns>The limited number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Limit(int value, int limit1, int limit2) =>
        limit1 > limit2 ? Math.Min(Math.Max(value, limit2), limit1) : Math.Min(Math.Max(value, limit1), limit2);

    /// <summary>Shifts a number right, rounding to the nearest and halves up.</summary>
    /// <param name="value">The number.</param>
    /// <param name="shift">The bits to shift by, at least one.</param>
    /// <returns>The rounded number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int RoundShift(int value, int shift) => shift == 1 ? (value >> 1) + (value & 1) : ((value >> (shift - 1)) + 1) >> 1;

    /// <summary>Shifts a 64 bit number right, rounding to the nearest and halves up.</summary>
    /// <param name="value">The number.</param>
    /// <param name="shift">The bits to shift by, at least one.</param>
    /// <returns>The rounded number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static long RoundShift(long value, int shift) => shift == 1 ? (value >> 1) + (value & 1) : ((value >> (shift - 1)) + 1) >> 1;

    /// <summary>Counts the zero bits above the highest set bit of a number.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The count; 32 for zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int LeadingZeros(int value) => BitOperations.LeadingZeroCount((uint)value);

    /// <summary>Takes the next number of the pseudo random sequence.</summary>
    /// <param name="seed">The last number.</param>
    /// <returns>The next number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Random(int seed) => unchecked(RandomIncrement + (seed * RandomMultiplier));

    /// <summary>Shifts a number left, letting its top bits fall off like the reference.</summary>
    /// <param name="value">The number.</param>
    /// <param name="shift">The bits to shift by.</param>
    /// <returns>The shifted number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ShiftLeft(int value, int shift) => (int)((uint)value << shift);

    /// <summary>Shifts a number left and limits it to the range of a 32 bit number instead of wrapping.</summary>
    /// <param name="value">The number.</param>
    /// <param name="shift">The bits to shift by.</param>
    /// <returns>The shifted number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ShiftLeftSaturate(int value, int shift) =>
        ShiftLeft(Math.Clamp(value, int.MinValue >> shift, int.MaxValue >> shift), shift);

    /// <summary>Divides two numbers and gives the result in a given fixed-point scale.</summary>
    /// <param name="dividend">The number to divide.</param>
    /// <param name="divisor">The number to divide by, not zero.</param>
    /// <param name="resultBits">The fractional bits of the result.</param>
    /// <returns>An approximation of <c>(dividend &lt;&lt; resultBits) / divisor</c>.</returns>
    internal static int DivideScaled(int dividend, int divisor, int resultBits)
    {
        var numeratorHeadroom = LeadingZeros(Math.Abs(dividend)) - 1;
        var numerator = ShiftLeft(dividend, numeratorHeadroom);
        var denominatorHeadroom = LeadingZeros(Math.Abs(divisor)) - 1;
        var denominator = ShiftLeft(divisor, denominatorHeadroom);
        var inverse = InverseNumerator / (denominator >> HalfBits);
        var result = MultiplyWordBottom(numerator, inverse);
        numerator = unchecked(numerator - ShiftLeft(MultiplyHigh(denominator, result), ResidualShift));
        result = MultiplyAddWordBottom(result, numerator, inverse);
        var shift = InverseBits + numeratorHeadroom - denominatorHeadroom - resultBits;
        if (shift < 0)
        {
            return ShiftLeftSaturate(result, -shift);
        }

        return shift < WordBits ? result >> shift : 0;
    }

    /// <summary>Inverts a number and gives the result in a given fixed-point scale.</summary>
    /// <param name="divisor">The number to invert, not zero.</param>
    /// <param name="resultBits">The fractional bits of the result.</param>
    /// <returns>An approximation of <c>(1 &lt;&lt; resultBits) / divisor</c>.</returns>
    internal static int InvertScaled(int divisor, int resultBits)
    {
        var headroom = LeadingZeros(Math.Abs(divisor)) - 1;
        var normal = ShiftLeft(divisor, headroom);
        var inverse = InverseNumerator / (normal >> HalfBits);
        var result = ShiftLeft(inverse, HalfBits);
        var error = ShiftLeft((1 << InverseBits) - MultiplyWordBottom(normal, inverse), ResidualShift);
        result = MultiplyAddWord(result, error, inverse);
        var shift = FullInverseBits - headroom - resultBits;
        if (shift <= 0)
        {
            return ShiftLeftSaturate(result, -shift);
        }

        return shift < WordBits ? result >> shift : 0;
    }

    /// <summary>Approximates a square root.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The root, within 10% above 15 and 2.5% above 120.</returns>
    internal static int SquareRootApproximation(int value)
    {
        if (value <= 0)
        {
            return 0;
        }

        var zeros = LeadingZeros(value);
        var fraction = BitOperations.RotateRight((uint)value, SquareRootFractionShift - zeros) & SquareRootFractionMask;
        var estimate = ((zeros & 1) != 0 ? SquareRootOne : SquareRootTwo) >> (zeros >> 1);
        return MultiplyAddWordBottom(estimate, estimate, MultiplyBottoms(SquareRootSlope, (int)fraction));
    }

    /// <summary>Raises two to a power given in Q7, with a close approximation that is cheap to compute.</summary>
    /// <param name="exponentFixedPoint7">The exponent in Q7.</param>
    /// <returns>The power, or zero for a negative exponent.</returns>
    internal static int PowerOfTwoFixedPoint7(int exponentFixedPoint7)
    {
        if (exponentFixedPoint7 < 0)
        {
            return 0;
        }

        var value = 1 << (exponentFixedPoint7 >> LogarithmFractionBits);
        var fraction = exponentFixedPoint7 & LogarithmFractionMask;
        var parabola = MultiplyAddWordBottom(fraction, MultiplyBottoms(fraction, (1 << LogarithmFractionBits) - fraction), LogarithmParabola);
        return exponentFixedPoint7 < LogarithmKnee
            ? unchecked(value + ((value * parabola) >> LogarithmFractionBits))
            : unchecked(value + ((value >> LogarithmFractionBits) * parabola));
    }

    /// <summary>Gets the largest exponent <see cref="PowerOfTwoFixedPoint7"/> is asked for when gains are turned back into a linear scale.</summary>
    /// <param name="exponentFixedPoint7">The exponent in Q7.</param>
    /// <returns>The exponent, limited to what the gain scale holds.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int LimitGainLogarithm(int exponentFixedPoint7) => Math.Min(exponentFixedPoint7, LogarithmCeiling);
}
