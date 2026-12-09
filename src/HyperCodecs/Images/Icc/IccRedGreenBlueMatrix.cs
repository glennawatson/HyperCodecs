// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Combines linear red-green-blue channels into D50 XYZ using the profile's matrix columns.</summary>
/// <param name="Red">The response to unit linear red.</param>
/// <param name="Green">The response to unit linear green.</param>
/// <param name="Blue">The response to unit linear blue.</param>
internal readonly record struct IccRedGreenBlueMatrix(IccXyz Red, IccXyz Green, IccXyz Blue)
{
    /// <summary>Reads an ICC 3-by-3 matrix encoded as nine row-major s15Fixed16Numbers.</summary>
    /// <param name="source">At least nine signed fixed-point coefficients.</param>
    /// <returns>The matrix as three columns.</returns>
    internal static IccRedGreenBlueMatrix Read(ReadOnlySpan<byte> source) => new(ReadColumn(source), ReadColumn(source[sizeof(int)..]), ReadColumn(source[(sizeof(int) + sizeof(int))..]));

    /// <summary>Applies the matrix to one linear red-green-blue triplet.</summary>
    /// <param name="red">The linear red response.</param>
    /// <param name="green">The linear green response.</param>
    /// <param name="blue">The linear blue response.</param>
    /// <returns>The corresponding XYZ color.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IccXyz Multiply(double red, double green, double blue)
    {
        if (!Vector128.IsHardwareAccelerated)
        {
            return MultiplyScalar(red, green, blue);
        }

        // Pack X and Y together, without depending on the memory layout of an XYZ value.
        var chromaticity = (Vector128.Create(Red.X, Red.Y) * red) + (Vector128.Create(Green.X, Green.Y) * green)
            + (Vector128.Create(Blue.X, Blue.Y) * blue);
        return new(chromaticity.GetElement(0), chromaticity.GetElement(1), (red * Red.Z) + (green * Green.Z) + (blue * Blue.Z));
    }

    /// <summary>Applies the same matrix without vector instructions.</summary>
    /// <param name="red">The linear red response.</param>
    /// <param name="green">The linear green response.</param>
    /// <param name="blue">The linear blue response.</param>
    /// <returns>The corresponding XYZ color.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IccXyz MultiplyScalar(double red, double green, double blue) =>
        new(
            (red * Red.X) + (green * Green.X) + (blue * Blue.X),
            (red * Red.Y) + (green * Green.Y) + (blue * Blue.Y),
            (red * Red.Z) + (green * Green.Z) + (blue * Blue.Z));

    /// <summary>Reads fixed-point coefficients spaced one matrix row apart.</summary>
    /// <param name="source">The tail from the first coefficient in this column.</param>
    /// <returns>The three values in the column.</returns>
    private static IccXyz ReadColumn(ReadOnlySpan<byte> source)
    {
        const int Row = IccLookupColorLookupTable.ProfileConnectionSpaceChannels * sizeof(int);
        return new(IccCurveReader.ReadFixedPoint(source), IccCurveReader.ReadFixedPoint(source[Row..]), IccCurveReader.ReadFixedPoint(source[(Row + Row)..]));
    }
}
