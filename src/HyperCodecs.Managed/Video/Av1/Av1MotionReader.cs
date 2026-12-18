// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Avif;

namespace HyperCodecs.Video.Av1;

/// <summary>Reads a new motion vector relative to the zero predictor of one isolated prediction block.</summary>
internal static class Av1MotionReader
{
    /// <summary>The number of fractional bits in an AV1 motion vector.</summary>
    private const int FractionBits = 3;

    /// <summary>The number of motion units in a whole pixel.</summary>
    private const int UnitsPerPixel = 1 << FractionBits;

    /// <summary>The vertical component flag of an MV joint.</summary>
    private const int JointVertical = 2;

    /// <summary>The default binary probability for an MV sign or its high-precision bit.</summary>
    private const int HalfProbability = Av1SymbolReader.Scale / 2;

    /// <summary>The default probability of the first class-zero magnitude.</summary>
    private const int ClassZeroBitProbability = 27_648;

    /// <summary>The default high-precision probability for a class-zero magnitude.</summary>
    private const int ClassZeroHighProbability = 20_480;

    /// <summary>The largest lower-pixel fractional field value, inferred for integer motion.</summary>
    private const int IntegerFraction = 3;

    /// <summary>Reads the motion vector joint and each coded component.</summary>
    /// <param name="symbols">The arithmetic reader using independent default contexts.</param>
    /// <param name="frame">The allowed motion precision.</param>
    /// <returns>The displacement in whole pixels.</returns>
    /// <exception cref="NotSupportedException">Fractional interpolation is required.</exception>
    internal static Av1MotionVector Read(ref Av1SymbolReader symbols, Av1InterFrame frame)
    {
        // AV1 §10.4.2, Default_Mv_Joint_Cdf, omitting the adaptation count.
        var joint = symbols.Read([0x1000, 0x2C00, 0x4B80, 0x8000]);
        var vertical = (joint & JointVertical) != 0 ? ReadComponent(ref symbols, frame) : 0;
        var horizontal = (joint & 1) != 0 ? ReadComponent(ref symbols, frame) : 0;
        if (((vertical | horizontal) & (UnitsPerPixel - 1)) != 0)
        {
            throw new NotSupportedException("Managed AV1 video decoding does not implement fractional motion interpolation.");
        }

        return new(horizontal >> FractionBits, vertical >> FractionBits);
    }

    /// <summary>Reads an AV1 §5.11.32 signed motion component in eighth-pixel units.</summary>
    /// <param name="symbols">The arithmetic tile reader.</param>
    /// <param name="frame">The allowed motion precision.</param>
    /// <returns>The signed motion delta.</returns>
    private static int ReadComponent(ref Av1SymbolReader symbols, Av1InterFrame frame)
    {
        var negative = symbols.ReadBit(HalfProbability) != 0;
        var magnitudeClass = symbols.Read([0x7000, 0x7900, 0x7C72, 0x7E40, 0x7F27, 0x7F90, 0x7FE4, 0x7FF5, 0x7FFA, 0x7FFF, 0x8000]);
        var whole = ReadWhole(ref symbols, magnitudeClass);
        var fraction = frame.IntegerMotion ? IntegerFraction : ReadFraction(ref symbols, magnitudeClass, whole);
        var high = frame.HighPrecision ? symbols.ReadBit(magnitudeClass == 0 ? ClassZeroHighProbability : HalfProbability) : 1;
        var magnitude = (whole << FractionBits) + (fraction << 1) + high + 1;
        return negative ? -magnitude : magnitude;
    }

    /// <summary>Reads the integer-scale portion of a motion component.</summary>
    /// <param name="symbols">The arithmetic tile reader.</param>
    /// <param name="magnitudeClass">The signalled magnitude class.</param>
    /// <returns>The magnification before the fractional offset and mandatory one.</returns>
    private static int ReadWhole(ref Av1SymbolReader symbols, int magnitudeClass)
    {
        if (magnitudeClass == 0)
        {
            return symbols.ReadBit(ClassZeroBitProbability);
        }

        ReadOnlySpan<ushort> probabilities = [0x4400, 0x4600, 0x4A00, 0x5000, 0x5800, 0x6000, 0x7000, 0x7500, 0x7500, 0x7800];
        var whole = 1 << magnitudeClass;
        for (var bit = 0; bit < magnitudeClass; bit++)
        {
            whole |= symbols.ReadBit(probabilities[bit]) << bit;
        }

        return whole;
    }

    /// <summary>Reads the two lower precision fraction bits for a non-integer-motion frame.</summary>
    /// <param name="symbols">The arithmetic tile reader.</param>
    /// <param name="magnitudeClass">The signalled magnitude class.</param>
    /// <param name="whole">The decoded integer portion.</param>
    /// <returns>The fraction symbol.</returns>
    private static int ReadFraction(ref Av1SymbolReader symbols, int magnitudeClass, int whole)
    {
        if (magnitudeClass != 0)
        {
            return symbols.Read([0x2000, 0x4400, 0x5300, 0x8000]);
        }

        return whole == 0 ? symbols.Read([0x4000, 0x6000, 0x6800, 0x8000]) : symbols.Read([0x3000, 0x5300, 0x5E40, 0x8000]);
    }
}
