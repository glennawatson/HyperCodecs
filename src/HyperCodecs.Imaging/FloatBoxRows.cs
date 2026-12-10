// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Box averages and row arithmetic on rows of channel values held as floats.</summary>
internal static class FloatBoxRows
{
    /// <summary>
    /// Averages every pixel of a row over its box with a running sum, leaving out pixels past either end.
    /// Only pixels within a box of an end need their own divisor; the rest share one.
    /// </summary>
    /// <param name="input">The row's channel values.</param>
    /// <param name="reach">The box.</param>
    /// <param name="output">The averages, the same length and not the same memory.</param>
    internal static void Across(ReadOnlySpan<float> input, BoxReach reach, Span<float> output)
    {
        var width = input.Length / FramePixel.Bytes;
        ref var from = ref MemoryMarshal.GetReference(input);
        ref var to = ref MemoryMarshal.GetReference(output);
        var inner = 1F / reach.Size;
        var sum = Vector128<float>.Zero;
        for (var pixel = 0; pixel <= Math.Min(width - 1, reach.After); pixel++)
        {
            sum += Vector128.LoadUnsafe(ref from, (nuint)(pixel * FramePixel.Bytes));
        }

        for (var x = 0; x < width; x++)
        {
            var scale = x >= reach.Before && x + reach.After < width ? inner : 1F / reach.Covered(x, width);
            (sum * scale).StoreUnsafe(ref to, (nuint)(x * FramePixel.Bytes));
            var entering = x + 1 + reach.After;
            if (entering < width)
            {
                sum += Vector128.LoadUnsafe(ref from, (nuint)(entering * FramePixel.Bytes));
            }

            var leaving = x - reach.Before;
            if (leaving >= 0)
            {
                sum -= Vector128.LoadUnsafe(ref from, (nuint)(leaving * FramePixel.Bytes));
            }
        }
    }

    /// <summary>Adds a row to a total.</summary>
    /// <param name="total">The total.</param>
    /// <param name="row">The row, the same length.</param>
    internal static void Add(Span<float> total, ReadOnlySpan<float> row)
    {
        ref var to = ref MemoryMarshal.GetReference(total);
        ref var from = ref MemoryMarshal.GetReference(row);
        var index = 0;
        for (; index <= total.Length - Vector256<float>.Count; index += Vector256<float>.Count)
        {
            (Vector256.LoadUnsafe(ref to, (nuint)index) + Vector256.LoadUnsafe(ref from, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
        }

        for (; index < total.Length; index += Vector128<float>.Count)
        {
            (Vector128.LoadUnsafe(ref to, (nuint)index) + Vector128.LoadUnsafe(ref from, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
        }
    }

    /// <summary>Takes a row away from a total.</summary>
    /// <param name="total">The total.</param>
    /// <param name="row">The row, the same length.</param>
    internal static void Subtract(Span<float> total, ReadOnlySpan<float> row)
    {
        ref var to = ref MemoryMarshal.GetReference(total);
        ref var from = ref MemoryMarshal.GetReference(row);
        var index = 0;
        for (; index <= total.Length - Vector256<float>.Count; index += Vector256<float>.Count)
        {
            (Vector256.LoadUnsafe(ref to, (nuint)index) - Vector256.LoadUnsafe(ref from, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
        }

        for (; index < total.Length; index += Vector128<float>.Count)
        {
            (Vector128.LoadUnsafe(ref to, (nuint)index) - Vector128.LoadUnsafe(ref from, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
        }
    }
}
