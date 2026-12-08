// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.Vp6;

/// <summary>The VP6 inverse transform of section 16, with the rounding and shortcuts of the reference decoder.</summary>
/// <remarks>
/// Coefficients are stored transposed: storage index <c>column * 8 + row</c> holds the coefficient of vertical frequency
/// <c>row</c> and horizontal frequency <c>column</c>. The first pass works along horizontal frequencies and keeps 16-bit
/// intermediate results; the second pass rounds by 8 before its divide by 16. The reference decoder chooses a cheaper
/// transform from the last coded position, which drops any coefficient outside the low 4 by 4 frequencies, and adds only
/// the first coefficient, rounded differently, when nothing else is coded.
/// </remarks>
internal static class Vp6InverseTransform
{
    /// <summary>The largest choice that uses the low-frequency transform.</summary>
    private const int LowFrequencyChoice = 10;

    /// <summary>The number of low frequencies kept in each direction by the low-frequency transform.</summary>
    private const int LowFrequencies = 4;

    /// <summary>The scaled cosine of pi / 16.</summary>
    private const int Cos1 = 64_277;

    /// <summary>The scaled cosine of 2 pi / 16.</summary>
    private const int Cos2 = 60_547;

    /// <summary>The scaled cosine of 3 pi / 16.</summary>
    private const int Cos3 = 54_491;

    /// <summary>The scaled cosine of 4 pi / 16.</summary>
    private const int Cos4 = 46_341;

    /// <summary>The scaled cosine of 5 pi / 16.</summary>
    private const int Cos5 = 36_410;

    /// <summary>The scaled cosine of 6 pi / 16.</summary>
    private const int Cos6 = 25_080;

    /// <summary>The scaled cosine of 7 pi / 16.</summary>
    private const int Cos7 = 12_785;

    /// <summary>The fixed-point shift of the constants.</summary>
    private const int ConstantShift = 16;

    /// <summary>The rounding added in the second pass.</summary>
    private const int Rounding = 8;

    /// <summary>The final shift.</summary>
    private const int OutputShift = 4;

    /// <summary>The intra sample offset.</summary>
    private const int IntraOffset = 128;

    /// <summary>The rounding of the first-coefficient-only addition.</summary>
    private const int FirstOnlyRounding = 15;

    /// <summary>The shift of the first-coefficient-only addition.</summary>
    private const int FirstOnlyShift = 5;

    /// <summary>The shift pair that wraps a lane to 16 bits.</summary>
    private const int ShortShift = 16;

    /// <summary>The block width.</summary>
    private const int Size = Vp6Geometry.BlockSize;

    /// <summary>Writes an intra block and clears its coefficients.</summary>
    /// <param name="destination">The plane.</param>
    /// <param name="offset">The block's first sample.</param>
    /// <param name="stride">The distance between the block's rows.</param>
    /// <param name="coefficients">The 64 coefficients in transposed order.</param>
    /// <param name="choice">The transform choice from the last coded position.</param>
    internal static void Put(Span<byte> destination, int offset, int stride, Span<short> coefficients, int choice)
    {
        if (choice <= LowFrequencyChoice && choice != 1)
        {
            KeepLowFrequencies(coefficients);
        }

        Transform(destination, offset, stride, coefficients, true);
        coefficients.Clear();
    }

    /// <summary>Adds a residual block to its prediction and clears its coefficients.</summary>
    /// <param name="destination">The plane holding the prediction.</param>
    /// <param name="offset">The block's first sample.</param>
    /// <param name="stride">The distance between the block's rows.</param>
    /// <param name="coefficients">The 64 coefficients in transposed order.</param>
    /// <param name="choice">The transform choice from the last coded position.</param>
    internal static void Add(Span<byte> destination, int offset, int stride, Span<short> coefficients, int choice)
    {
        if (choice <= 1)
        {
            AddFirstOnly(destination, offset, stride, coefficients[0]);
            coefficients[0] = 0;
            return;
        }

        if (choice <= LowFrequencyChoice)
        {
            KeepLowFrequencies(coefficients);
        }

        Transform(destination, offset, stride, coefficients, false);
        coefficients.Clear();
    }

    /// <summary>Runs both passes eight lanes at a time when the hardware allows, otherwise one value at a time.</summary>
    /// <param name="destination">The plane.</param>
    /// <param name="offset">The block's first sample.</param>
    /// <param name="stride">The distance between rows.</param>
    /// <param name="block">The coefficients, overwritten by the first pass.</param>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Transform(Span<byte> destination, int offset, int stride, Span<short> block, bool isIntra) =>
        Transform(destination, offset, stride, block, isIntra, Vector256.IsHardwareAccelerated);

    /// <summary>Runs both passes with the lane path or the one-value path, as chosen, so each path can be run on any hardware.</summary>
    /// <param name="destination">The plane.</param>
    /// <param name="offset">The block's first sample.</param>
    /// <param name="stride">The distance between rows.</param>
    /// <param name="block">The coefficients, overwritten by the first pass.</param>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    /// <param name="usesLanes">Whether to run eight lanes at a time rather than one value at a time.</param>
    internal static void Transform(Span<byte> destination, int offset, int stride, Span<short> block, bool isIntra, bool usesLanes)
    {
        if (block[1..(Size * Size)].IndexOfAnyExcept((short)0) < 0)
        {
            TransformFirstOnly(destination, offset, stride, block[0], isIntra);
            return;
        }

        if (usesLanes)
        {
            TransformLanes(destination, offset, stride, block, isIntra);
            return;
        }

        TransformScalar(destination, offset, stride, block, isIntra);
    }

    /// <summary>
    /// Runs both passes on eight lanes at once: the first pass across the eight vertical frequencies, the second across the
    /// eight columns. A column whose only nonzero term is its first needs no shortcut here, because the reference decoder's
    /// single rounding of such a column gives the same value as the full pass.
    /// </summary>
    /// <param name="destination">The plane.</param>
    /// <param name="offset">The block's first sample.</param>
    /// <param name="stride">The distance between rows.</param>
    /// <param name="block">The coefficients; left unchanged.</param>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    internal static void TransformLanes(Span<byte> destination, int offset, int stride, Span<short> block, bool isIntra)
    {
        var area = destination.Slice(offset, ((Size - 1) * stride) + Size);
        Span<Vector256<int>> lanes = stackalloc Vector256<int>[Size];
        Span<Vector256<int>> results = stackalloc Vector256<int>[Size];
        Span<int> byColumn = stackalloc int[Size * Size];
        Span<int> byFrequency = stackalloc int[Size * Size];
        ref var coefficients = ref MemoryMarshal.GetReference(block[..(Size * Size)]);
        for (var column = 0; column < Size; column++)
        {
            var packed = Vector128.LoadUnsafe(ref coefficients, (nuint)(column * Size));
            lanes[column] = Vector256.Create(Vector128.WidenLower(packed), Vector128.WidenUpper(packed));
        }

        ButterflyLanes(lanes, Vector256<int>.Zero, results);

        // The first pass keeps 16-bit results; turn its columns of vertical frequencies into rows across the columns.
        for (var column = 0; column < Size; column++)
        {
            Vector256.ShiftRightArithmetic(Vector256.ShiftLeft(results[column], ShortShift), ShortShift).CopyTo(byColumn[(column * Size)..]);
        }

        for (var frequency = 0; frequency < Size; frequency++)
        {
            for (var column = 0; column < Size; column++)
            {
                byFrequency[(frequency * Size) + column] = byColumn[(column * Size) + frequency];
            }

            lanes[frequency] = Vector256.Create((ReadOnlySpan<int>)byFrequency.Slice(frequency * Size, Size));
        }

        ButterflyLanes(lanes, Vector256.Create(Rounding + (isIntra ? IntraOffset << OutputShift : 0)), results);
        ref var samples = ref MemoryMarshal.GetReference(area);
        for (var row = 0; row < Size; row++)
        {
            ref var line = ref Unsafe.Add(ref samples, row * stride);
            var values = Vector256.ShiftRightArithmetic(results[row], OutputShift);
            if (!isIntra)
            {
                var existing = Vector128.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(ref line)).AsByte());
                values += Vector256.Create(Vector128.WidenLower(existing), Vector128.WidenUpper(existing)).AsInt32();
            }

            var clamped = Vector256.Clamp(values, Vector256<int>.Zero, Vector256.Create((int)byte.MaxValue));
            var narrowed = Vector256.Narrow(Vector256.Narrow(clamped, clamped), Vector256<short>.Zero);
            Unsafe.WriteUnaligned(ref line, narrowed.AsUInt64().ToScalar());
        }
    }

    /// <summary>Runs both passes one value at a time and stores or adds the result.</summary>
    /// <param name="destination">The plane.</param>
    /// <param name="offset">The block's first sample.</param>
    /// <param name="stride">The distance between rows.</param>
    /// <param name="block">The coefficients, overwritten by the first pass.</param>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    internal static void TransformScalar(Span<byte> destination, int offset, int stride, Span<short> block, bool isIntra)
    {
        Span<int> input = stackalloc int[Size];
        Span<int> output = stackalloc int[Size];
        FirstPasses(block, input, output);
        var bias = Rounding + (isIntra ? IntraOffset << OutputShift : 0);
        for (var column = 0; column < Size; column++)
        {
            var frequencies = block.Slice(column * Size, Size);
            if (frequencies[1..].IndexOfAnyExcept((short)0) < 0)
            {
                WriteFirstOnly(destination, offset + column, stride, frequencies[0], isIntra);
                continue;
            }

            for (var row = 0; row < Size; row++)
            {
                input[row] = frequencies[row];
            }

            Butterfly(input, bias, output);
            for (var row = 0; row < Size; row++)
            {
                var position = offset + column + (row * stride);
                var value = output[row] >> OutputShift;
                destination[position] = Clip(isIntra ? value : destination[position] + value);
            }
        }
    }

    /// <summary>
    /// Writes a block whose only nonzero coefficient is its first. Both passes then give one value: the first pass spreads
    /// the scaled coefficient, kept to 16 bits, along its row, and the second rounds it once.
    /// </summary>
    /// <param name="destination">The plane.</param>
    /// <param name="offset">The block's first sample.</param>
    /// <param name="stride">The distance between rows.</param>
    /// <param name="first">The first coefficient.</param>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    private static void TransformFirstOnly(Span<byte> destination, int offset, int stride, int first, bool isIntra)
    {
        var spread = unchecked((short)Scale(Cos4, first));
        var value = ((Cos4 * spread) + (Rounding << ConstantShift)) >> (ConstantShift + OutputShift);
        for (var row = 0; row < Size; row++)
        {
            var line = destination.Slice(offset + (row * stride), Size);
            if (isIntra)
            {
                line.Fill(Clip(IntraOffset + value));
                continue;
            }

            for (var column = 0; column < Size; column++)
            {
                line[column] = Clip(line[column] + value);
            }
        }
    }

    /// <summary>Clears every coefficient outside the low 4 by 4 frequencies.</summary>
    /// <param name="coefficients">The coefficients in transposed order.</param>
    private static void KeepLowFrequencies(Span<short> coefficients)
    {
        for (var column = 0; column < Size; column++)
        {
            var start = column < LowFrequencies ? LowFrequencies : 0;
            coefficients.Slice((column * Size) + start, Size - start).Clear();
        }
    }

    /// <summary>Adds the rounded first coefficient to every sample.</summary>
    /// <param name="destination">The plane.</param>
    /// <param name="offset">The block's first sample.</param>
    /// <param name="stride">The distance between rows.</param>
    /// <param name="first">The dequantized first coefficient.</param>
    private static void AddFirstOnly(Span<byte> destination, int offset, int stride, int first)
    {
        var value = (first + FirstOnlyRounding) >> FirstOnlyShift;
        for (var row = 0; row < Size; row++)
        {
            var line = destination.Slice(offset + (row * stride), Size);
            for (var column = 0; column < Size; column++)
            {
                line[column] = Clip(line[column] + value);
            }
        }
    }

    /// <summary>Transforms the horizontal frequencies of each vertical frequency, keeping 16-bit results.</summary>
    /// <param name="block">The coefficients, overwritten.</param>
    /// <param name="input">Work space for one pass's inputs.</param>
    /// <param name="output">Work space for one pass's outputs.</param>
    private static void FirstPasses(Span<short> block, Span<int> input, Span<int> output)
    {
        for (var row = 0; row < Size; row++)
        {
            var any = 0;
            for (var column = 0; column < Size; column++)
            {
                input[column] = block[(column * Size) + row];
                any |= input[column];
            }

            if (any == 0)
            {
                continue;
            }

            Butterfly(input, 0, output);
            for (var column = 0; column < Size; column++)
            {
                block[(column * Size) + row] = unchecked((short)output[column]);
            }
        }
    }

    /// <summary>Writes a column whose only nonzero term is its first, using the reference decoder's single rounding.</summary>
    /// <param name="destination">The plane.</param>
    /// <param name="offset">The column's first sample.</param>
    /// <param name="stride">The distance between rows.</param>
    /// <param name="first">The first term.</param>
    /// <param name="isIntra">Whether to store with the intra offset rather than add.</param>
    private static void WriteFirstOnly(Span<byte> destination, int offset, int stride, int first, bool isIntra)
    {
        var value = ((Cos4 * first) + (Rounding << ConstantShift)) >> (ConstantShift + OutputShift);
        for (var row = 0; row < Size; row++)
        {
            var position = offset + (row * stride);
            destination[position] = Clip(isIntra ? IntraOffset + value : destination[position] + value);
        }
    }

    /// <summary>Computes one eight-point pass.</summary>
    /// <param name="input">The eight frequencies.</param>
    /// <param name="bias">The amount added to the two even terms before they are combined.</param>
    /// <param name="output">Receives the eight results.</param>
    private static void Butterfly(ReadOnlySpan<int> input, int bias, Span<int> output)
    {
        var firstRotated = Scale(Cos1, input[1]) + Scale(Cos7, input[7]);
        var seventhRotated = Scale(Cos7, input[1]) - Scale(Cos1, input[7]);
        var thirdRotated = Scale(Cos3, input[3]) + Scale(Cos5, input[5]);
        var fifthRotated = Scale(Cos3, input[5]) - Scale(Cos5, input[3]);
        var outerDifference = Scale(Cos4, firstRotated - thirdRotated);
        var innerDifference = Scale(Cos4, seventhRotated - fifthRotated);
        var outerSum = firstRotated + thirdRotated;
        var innerSum = seventhRotated + fifthRotated;
        var zeroAndFourSum = Scale(Cos4, input[0] + input[4]) + bias;
        var zeroAndFourDifference = Scale(Cos4, input[0] - input[4]) + bias;
        var secondRotated = Scale(Cos2, input[2]) + Scale(Cos6, input[6]);
        var sixthRotated = Scale(Cos6, input[2]) - Scale(Cos2, input[6]);
        var evenDifference = zeroAndFourSum - secondRotated;
        var evenSum = zeroAndFourSum + secondRotated;
        var upper = zeroAndFourDifference + outerDifference;
        var oddDifference = innerDifference - sixthRotated;
        var lower = zeroAndFourDifference - outerDifference;
        var oddSum = innerDifference + sixthRotated;
        output[0] = evenSum + outerSum;
        output[7] = evenSum - outerSum;
        output[1] = upper + oddSum;
        output[2] = upper - oddSum;
        output[3] = evenDifference + innerSum;
        output[4] = evenDifference - innerSum;
        output[5] = lower + oddDifference;
        output[6] = lower - oddDifference;
    }

    /// <summary>Computes eight passes of the 8-point transform at once, one in each lane.</summary>
    /// <param name="input">The eight frequencies, each holding one pass's value in every lane.</param>
    /// <param name="bias">The amount added to the two even terms before they are combined.</param>
    /// <param name="output">Receives the eight results.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ButterflyLanes(ReadOnlySpan<Vector256<int>> input, Vector256<int> bias, Span<Vector256<int>> output)
    {
        var firstRotated = ScaleLanes(Cos1, input[1]) + ScaleLanes(Cos7, input[7]);
        var seventhRotated = ScaleLanes(Cos7, input[1]) - ScaleLanes(Cos1, input[7]);
        var thirdRotated = ScaleLanes(Cos3, input[3]) + ScaleLanes(Cos5, input[5]);
        var fifthRotated = ScaleLanes(Cos3, input[5]) - ScaleLanes(Cos5, input[3]);
        var outerDifference = ScaleLanes(Cos4, firstRotated - thirdRotated);
        var innerDifference = ScaleLanes(Cos4, seventhRotated - fifthRotated);
        var outerSum = firstRotated + thirdRotated;
        var innerSum = seventhRotated + fifthRotated;
        var zeroAndFourSum = ScaleLanes(Cos4, input[0] + input[4]) + bias;
        var zeroAndFourDifference = ScaleLanes(Cos4, input[0] - input[4]) + bias;
        var secondRotated = ScaleLanes(Cos2, input[2]) + ScaleLanes(Cos6, input[6]);
        var sixthRotated = ScaleLanes(Cos6, input[2]) - ScaleLanes(Cos2, input[6]);
        var evenDifference = zeroAndFourSum - secondRotated;
        var evenSum = zeroAndFourSum + secondRotated;
        var upper = zeroAndFourDifference + outerDifference;
        var oddDifference = innerDifference - sixthRotated;
        var lower = zeroAndFourDifference - outerDifference;
        var oddSum = innerDifference + sixthRotated;
        output[0] = evenSum + outerSum;
        output[7] = evenSum - outerSum;
        output[1] = upper + oddSum;
        output[2] = upper - oddSum;
        output[3] = evenDifference + innerSum;
        output[4] = evenDifference - innerSum;
        output[5] = lower + oddDifference;
        output[6] = lower - oddDifference;
    }

    /// <summary>Multiplies every lane by a scaled constant with 32-bit wrap, then drops the fraction.</summary>
    /// <param name="constant">The scaled constant.</param>
    /// <param name="value">The lanes.</param>
    /// <returns>The products, shifted.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> ScaleLanes(int constant, Vector256<int> value) => Vector256.ShiftRightArithmetic(value * constant, ConstantShift);

    /// <summary>Multiplies by a scaled constant with 32-bit wrap, then drops the fraction.</summary>
    /// <param name="constant">The scaled constant.</param>
    /// <param name="value">The value.</param>
    /// <returns>The product, shifted.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Scale(int constant, int value) => unchecked(constant * value) >> ConstantShift;

    /// <summary>Clips a value to a byte.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The clipped sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Clip(int value) => (byte)Math.Clamp(value, byte.MinValue, byte.MaxValue);
}
