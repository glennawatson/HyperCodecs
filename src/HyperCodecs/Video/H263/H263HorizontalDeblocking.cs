// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.H263;

/// <summary>Applies Annex J to eight adjacent columns using the four rows around a horizontal edge.</summary>
internal static class H263HorizontalDeblocking
{
    /// <summary>The weight of either inner sample in the edge difference.</summary>
    private const int InnerShift = 2;

    /// <summary>The binary shift of the signed outer difference.</summary>
    private const int OuterShift = 2;

    /// <summary>The binary shift of the signed edge difference.</summary>
    private const int DifferenceShift = 3;

    /// <summary>The shift that expands a signed lane's sign bit.</summary>
    private const int SignShift = (sizeof(short) * 8) - 1;

    /// <summary>Filters a complete horizontal edge within one macroblock.</summary>
    /// <param name="plane">The plane receiving the filtered samples.</param>
    /// <param name="offset">The starting column in the row immediately below the boundary.</param>
    /// <param name="count">The samples along the edge, in groups of eight.</param>
    /// <param name="stride">The samples between adjacent rows.</param>
    /// <param name="strength">The positive filter strength.</param>
    internal static void Filter(Span<byte> plane, int offset, int count, int stride, int strength)
    {
        ref var start = ref MemoryMarshal.GetReference(plane);
        var twiceStrength = Vector128.Create((short)(strength + strength));
        var limit = offset + count;
        for (var column = offset; column < limit; column += Vector64<byte>.Count)
        {
            FilterColumns(ref start, column, stride, twiceStrength);
        }
    }

    /// <summary>Calculates the two filter adjustments and updates all four rows in a group of eight columns.</summary>
    /// <param name="start">The first byte of the picture plane.</param>
    /// <param name="below">The first sample immediately below the boundary.</param>
    /// <param name="stride">The samples per row of the plane.</param>
    /// <param name="twiceStrength">Twice the filter strength in each lane.</param>
    private static void FilterColumns(ref byte start, int below, int stride, Vector128<short> twiceStrength)
    {
        var above = below - stride;
        var first = above - stride;
        var last = below + stride;
        var outerFirst = Load(ref start, first);
        var innerFirst = Load(ref start, above);
        var innerSecond = Load(ref start, below);
        var outerSecond = Load(ref start, last);
        var outerDifference = outerFirst - outerSecond;
        var difference = Divide(outerDifference + ((innerSecond - innerFirst) << InnerShift), DifferenceShift);
        var magnitude = Vector128.Abs(difference);
        var ramp = Vector128.Max(Vector128<short>.Zero, Vector128.Min(magnitude, twiceStrength - magnitude));
        if (Vector128.EqualsAll(ramp, Vector128<short>.Zero))
        {
            return;
        }

        var sign = difference >> SignShift;
        var innerAdjustment = (ramp ^ sign) - sign;
        var outerLimit = ramp >> 1;
        var outerAdjustment = Vector128.Max(-outerLimit, Vector128.Min(outerLimit, Divide(outerDifference, OuterShift)));
        var saturationLimit = Vector128.Create((short)byte.MaxValue);
        Store(ref start, first, outerFirst - outerAdjustment);
        Store(ref start, above, Vector128.Max(Vector128<short>.Zero, Vector128.Min(saturationLimit, innerFirst + innerAdjustment)));
        Store(ref start, below, Vector128.Max(Vector128<short>.Zero, Vector128.Min(saturationLimit, innerSecond - innerAdjustment)));
        Store(ref start, last, outerSecond + outerAdjustment);
    }

    /// <summary>Divides signed lanes by a power of two, truncating toward zero as required by J.3.</summary>
    /// <param name="value">The signed lane values.</param>
    /// <param name="shift">The base-two logarithm of the divisor.</param>
    /// <returns>The truncated quotients.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Divide(Vector128<short> value, int shift)
    {
        var bias = Vector128.Create((short)((1 << shift) - 1));
        return (value + ((value >> SignShift) & bias)) >> shift;
    }

    /// <summary>Loads exactly eight bytes and widens them into signed arithmetic lanes.</summary>
    /// <param name="start">The plane's first byte.</param>
    /// <param name="offset">The row sample offset.</param>
    /// <returns>The widened samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Load(ref byte start, int offset) =>
        Vector128.WidenLower(Vector64.LoadUnsafe(ref start, (nuint)offset).ToVector128()).AsInt16();

    /// <summary>Writes eight samples whose lanes are already within the byte range.</summary>
    /// <param name="start">The plane's first byte.</param>
    /// <param name="offset">The first sample being updated in the row.</param>
    /// <param name="values">The clipped lane values.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store(ref byte start, int offset, Vector128<short> values) =>
        Vector128.Narrow(values.AsUInt16(), Vector128<ushort>.Zero).GetLower().StoreUnsafe(ref start, (nuint)offset);
}
