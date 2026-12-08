// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Video.H263;

/// <summary>Compares and reconstructs rows of eight or sixteen samples.</summary>
internal static class H263MotionRows
{
    /// <summary>Gets the whole-pixel or bilinear prediction for a full luma macroblock row.</summary>
    /// <param name="reference">The reference plane, with all sixteen samples present at each offset.</param>
    /// <param name="offset">The integer part of the prediction's first sample position.</param>
    /// <param name="halfColumn">One for horizontal interpolation or zero.</param>
    /// <param name="halfRow">The stride for vertical interpolation or zero.</param>
    /// <param name="roundsDown">Whether to use the lower rounding offsets.</param>
    /// <returns>The sixteen predicted samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> Predict(ReadOnlySpan<byte> reference, int offset, int halfColumn, int halfRow, bool roundsDown) =>
        Predict(reference, offset, halfColumn, halfRow, roundsDown, narrow: false);

    /// <summary>Gets the whole-pixel or bilinear prediction for an eight- or sixteen-sample row.</summary>
    /// <param name="reference">The packed reference plane.</param>
    /// <param name="offset">The integer part of the first sample position.</param>
    /// <param name="halfColumn">One for horizontal interpolation or zero.</param>
    /// <param name="halfRow">The stride for vertical interpolation or zero.</param>
    /// <param name="roundsDown">Whether to use the lower rounding offsets.</param>
    /// <param name="narrow">Whether to load eight samples, leaving the upper lanes zero.</param>
    /// <returns>The predicted samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> Predict(ReadOnlySpan<byte> reference, int offset, int halfColumn, int halfRow, bool roundsDown, bool narrow) =>
        Predict(reference, offset, halfColumn, halfRow, roundsDown, narrow, Sse2.IsSupported);

    /// <summary>Gets the whole-pixel or bilinear prediction for an eight- or sixteen-sample row, choosing how samples are averaged.</summary>
    /// <param name="reference">The packed reference plane.</param>
    /// <param name="offset">The integer part of the first sample position.</param>
    /// <param name="halfColumn">One for horizontal interpolation or zero.</param>
    /// <param name="halfRow">The stride for vertical interpolation or zero.</param>
    /// <param name="roundsDown">Whether to use the lower rounding offsets.</param>
    /// <param name="narrow">Whether to load eight samples, leaving the upper lanes zero.</param>
    /// <param name="useSse2">Whether to average with the SSE2 instruction instead of widening.</param>
    /// <returns>The predicted samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> Predict(ReadOnlySpan<byte> reference, int offset, int halfColumn, int halfRow, bool roundsDown, bool narrow, bool useSse2)
    {
        ref var start = ref MemoryMarshal.GetReference(reference);
        var upperLeft = Load(ref start, offset, narrow);
        if (halfColumn == 0)
        {
            return halfRow == 0 ? upperLeft : Average(upperLeft, Load(ref start, offset + halfRow, narrow), roundsDown, useSse2);
        }

        var upperRight = Load(ref start, offset + halfColumn, narrow);
        if (halfRow == 0)
        {
            return Average(upperLeft, upperRight, roundsDown, useSse2);
        }

        var lowerLeft = Load(ref start, offset + halfRow, narrow);
        var lowerRight = Load(ref start, offset + halfRow + halfColumn, narrow);
        return AverageFour(upperLeft, upperRight, lowerLeft, lowerRight, roundsDown);
    }

    /// <summary>Sums the absolute differences against the predicted row.</summary>
    /// <param name="source">The eight or sixteen source samples.</param>
    /// <param name="prediction">The predicted samples, with unused lanes zero.</param>
    /// <returns>The row's absolute error.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int AbsoluteError(ReadOnlySpan<byte> source, Vector128<byte> prediction) => AbsoluteError(source, prediction, Sse2.IsSupported);

    /// <summary>Sums the absolute differences against the predicted row, choosing how the differences are summed.</summary>
    /// <param name="source">The eight or sixteen source samples.</param>
    /// <param name="prediction">The predicted samples, with unused lanes zero.</param>
    /// <param name="useSse2">Whether to sum with the SSE2 instruction instead of widening.</param>
    /// <returns>The row's absolute error.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int AbsoluteError(ReadOnlySpan<byte> source, Vector128<byte> prediction, bool useSse2)
    {
        var original = Load(ref MemoryMarshal.GetReference(source), 0, source.Length == Vector64<byte>.Count);
        if (useSse2)
        {
            var sums = Sse2.SumAbsoluteDifferences(original, prediction).AsUInt64();
            return (int)(sums.ToScalar() + sums.GetElement(1));
        }

        var difference = Vector128.Max(original, prediction) - Vector128.Min(original, prediction);
        return Vector128.Sum(Vector128.WidenLower(difference) + Vector128.WidenUpper(difference));
    }

    /// <summary>Loads only the samples needed by the block, including at a reference row's last block.</summary>
    /// <param name="start">The first byte of the reference plane.</param>
    /// <param name="offset">The index of the first requested sample.</param>
    /// <param name="narrow">Whether only the eight low lanes are needed.</param>
    /// <returns>The requested samples, with any unused lanes zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Load(ref byte start, int offset, bool narrow) =>
        narrow ? Vector64.LoadUnsafe(ref start, (nuint)offset).ToVector128() : Vector128.LoadUnsafe(ref start, (nuint)offset);

    /// <summary>Averages two samples with the selected rounding.</summary>
    /// <param name="first">The first contributing samples.</param>
    /// <param name="second">The second contributing samples.</param>
    /// <param name="roundsDown">Whether to round down on odd sums.</param>
    /// <param name="useSse2">Whether to average with the SSE2 instruction.</param>
    /// <returns>The rounded averages.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Average(Vector128<byte> first, Vector128<byte> second, bool roundsDown, bool useSse2)
    {
        if (useSse2)
        {
            var roundedUp = Sse2.Average(first, second);
            return roundsDown ? roundedUp - ((first ^ second) & Vector128<byte>.One) : roundedUp;
        }

        var round = roundsDown ? Vector128<ushort>.Zero : Vector128<ushort>.One;
        var low = Vector128.WidenLower(first) + Vector128.WidenLower(second) + round;
        var high = Vector128.WidenUpper(first) + Vector128.WidenUpper(second) + round;
        return Vector128.Narrow(low >> 1, high >> 1);
    }

    /// <summary>Averages four samples before rounding so the diagonal prediction matches Figure 13.</summary>
    /// <param name="upperLeft">The top left samples.</param>
    /// <param name="upperRight">The top right samples.</param>
    /// <param name="lowerLeft">The bottom left samples.</param>
    /// <param name="lowerRight">The bottom right samples.</param>
    /// <param name="roundsDown">Whether to lower the rounding offset by one.</param>
    /// <returns>The bilinear predictions.</returns>
    private static Vector128<byte> AverageFour(Vector128<byte> upperLeft, Vector128<byte> upperRight, Vector128<byte> lowerLeft, Vector128<byte> lowerRight, bool roundsDown)
    {
        const ushort RoundingOffset = 2;
        const int AverageShift = 2;
        var round = Vector128.Create(roundsDown ? (ushort)1 : RoundingOffset);
        var low = Vector128.WidenLower(upperLeft) + Vector128.WidenLower(upperRight)
            + Vector128.WidenLower(lowerLeft) + Vector128.WidenLower(lowerRight) + round;
        var high = Vector128.WidenUpper(upperLeft) + Vector128.WidenUpper(upperRight)
            + Vector128.WidenUpper(lowerLeft) + Vector128.WidenUpper(lowerRight) + round;
        return Vector128.Narrow(low >> AverageShift, high >> AverageShift);
    }
}
