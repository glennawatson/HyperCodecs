// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.Vp8;

/// <summary>Filters contiguous VP8 sample lanes in the horizontal or vertical direction.</summary>
internal static class Vp8SubpixelVectors
{
    /// <summary>The byte sign bit, which recenters unsigned samples around zero before widening.</summary>
    private const byte Midpoint = 0x80;

    /// <summary>The fractional precision of the signed filter weights.</summary>
    private const int Precision = 7;

    /// <summary>The half-unit needed to round rather than truncate the filtered values.</summary>
    private const short Round = 1 << (Precision - 1);

    /// <summary>Filters a row of eight or sixteen samples where all taps are in bounds.</summary>
    /// <param name="input">The reference samples including all six tap positions.</param>
    /// <param name="output">The requested eight- or sixteen-sample output row.</param>
    /// <param name="taps">The fixed-point interpolation weights for one phase.</param>
    /// <param name="first">The offset of the first neighboring sample.</param>
    /// <param name="step">One sample horizontally or one stride vertically.</param>
    internal static void Filter(ReadOnlySpan<byte> input, Span<byte> output, ReadOnlySpan<short> taps, int first, int step)
    {
        var wide = output.Length == Vector128<byte>.Count;
        ref var source = ref MemoryMarshal.GetReference(input);
        var midpoint = Vector128.Create(Midpoint);
        var sumLow = Vector128.Create(Round);
        var sumHigh = sumLow;

        // The weights sum to 128. Centered inputs keep both positive and negative intermediate sums within signed 16 bits.
        for (var index = 0; index < taps.Length; index++)
        {
            var samples = (Load(ref source, (nuint)(first + (index * step)), wide) ^ midpoint).AsSByte();
            var weights = Vector128.Create(taps[index]);
            sumLow += Vector128.WidenLower(samples) * weights;
            sumHigh += Vector128.WidenUpper(samples) * weights;
        }

        var packed = Vector128.Narrow(Clip(sumLow), Clip(sumHigh)).AsByte() ^ midpoint;
        ref var destination = ref MemoryMarshal.GetReference(output);
        if (wide)
        {
            packed.StoreUnsafe(ref destination);
            return;
        }

        packed.GetLower().StoreUnsafe(ref destination);
    }

    /// <summary>Loads precisely the number of samples the caller can read at a tap.</summary>
    /// <param name="source">The reference to the beginning of the valid source.</param>
    /// <param name="offset">The current tap's offset.</param>
    /// <param name="wide">Whether the input has sixteen samples instead of eight.</param>
    /// <returns>The loaded samples, with unused lanes cleared.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Load(ref byte source, nuint offset, bool wide) =>
        wide ? Vector128.LoadUnsafe(ref source, offset) : Vector128.Create(Vector64.LoadUnsafe(ref source, offset), Vector64<byte>.Zero);

    /// <summary>Rounds and clips centered results to the signed byte range.</summary>
    /// <param name="sum">The accumulated signed filter values.</param>
    /// <returns>The centered samples ready to narrow.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Clip(Vector128<short> sum)
    {
        var rounded = Vector128.ShiftRightArithmetic(sum, Precision);
        return Vector128.Min(Vector128.Max(rounded, Vector128.Create((short)sbyte.MinValue)), Vector128.Create((short)sbyte.MaxValue));
    }
}
