// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>The row steps of a resample: widen bytes to floats, weigh across, then weigh down and round back to premultiplied bytes.</summary>
internal static class ResampleRows
{
    /// <summary>The largest channel value.</summary>
    private const float ChannelMax = byte.MaxValue;

    /// <summary>
    /// The channel values in a block of the vertical pass: 16 KiB, a whole number of pixels and of 256-bit vectors, which stays in the
    /// first-level cache while each weighed row adds into it. <c>ImageResampleLayoutBenchmarks</c> measured twelve 4K rows into a
    /// frame at 26.3 ms with this block, against 28.0 ms with 256 floats and 33.8 ms unblocked.
    /// </summary>
    private const int BlockFloats = 4096;

    /// <summary>Added before truncating so values round to nearest.</summary>
    private const float Half = 0.5F;

    /// <summary>Converts channel bytes to floats.</summary>
    /// <param name="pixels">The bytes.</param>
    /// <param name="floats">The floats, the same length.</param>
    internal static void Widen(ReadOnlySpan<byte> pixels, Span<float> floats)
    {
        ref var from = ref MemoryMarshal.GetReference(pixels);
        ref var to = ref MemoryMarshal.GetReference(floats);
        var index = 0;
        for (; index <= pixels.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var bytes = Vector128.LoadUnsafe(ref from, (nuint)index);
            var low = Vector128.WidenLower(bytes);
            var high = Vector128.WidenUpper(bytes);
            var second = (nuint)(index + Vector128<float>.Count);
            var third = second + (nuint)Vector128<float>.Count;
            Vector128.ConvertToSingle(Vector128.WidenLower(low)).StoreUnsafe(ref to, (nuint)index);
            Vector128.ConvertToSingle(Vector128.WidenUpper(low)).StoreUnsafe(ref to, second);
            Vector128.ConvertToSingle(Vector128.WidenLower(high)).StoreUnsafe(ref to, third);
            Vector128.ConvertToSingle(Vector128.WidenUpper(high)).StoreUnsafe(ref to, third + (nuint)Vector128<float>.Count);
        }

        for (; index < pixels.Length; index++)
        {
            floats[index] = pixels[index];
        }
    }

    /// <summary>Weighs source pixels across a row into result pixels.</summary>
    /// <param name="source">The source row's channel values.</param>
    /// <param name="axis">The horizontal weights.</param>
    /// <param name="target">The result row's channel values.</param>
    internal static void Across(ReadOnlySpan<float> source, ResampleAxis axis, Span<float> target)
    {
        // The axis was built for these row lengths, so every start, count and weight is in range and the loop reads through references.
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(target);
        ref var starts = ref MemoryMarshal.GetReference(axis.Starts);
        ref var counts = ref MemoryMarshal.GetReference(axis.Counts);
        ref var weights = ref MemoryMarshal.GetReference(axis.Weights);
        var taps = (nuint)axis.Taps;
        for (nuint pixel = 0; pixel < (nuint)axis.Length; pixel++)
        {
            ref var tapWeights = ref Unsafe.Add(ref weights, pixel * taps);
            ref var first = ref Unsafe.Add(ref from, (nuint)Unsafe.Add(ref starts, pixel) * FramePixel.Bytes);
            var count = (nuint)Unsafe.Add(ref counts, pixel);
            var sum = Vector128.Create(tapWeights) * Vector128.LoadUnsafe(ref first);
            for (nuint tap = 1; tap < count; tap++)
            {
                sum = Vector128.FusedMultiplyAdd(Vector128.Create(Unsafe.Add(ref tapWeights, tap)), Vector128.LoadUnsafe(ref first, tap * FramePixel.Bytes), sum);
            }

            sum.StoreUnsafe(ref to, pixel * FramePixel.Bytes);
        }
    }

    /// <summary>
    /// Weighs rows already resampled across into one result row of premultiplied bytes. It works through blocks small enough to stay
    /// in the first-level cache: the first row scales into the block, each further row adds with fused multiply-add, then the block
    /// is rounded to bytes.
    /// </summary>
    /// <param name="rows">The ring's channel values.</param>
    /// <param name="offsets">Where each weighted row starts in <paramref name="rows"/>.</param>
    /// <param name="weights">One weight per row.</param>
    /// <param name="pixels">The result row's bytes.</param>
    internal static void Down(ReadOnlySpan<float> rows, ReadOnlySpan<int> offsets, ReadOnlySpan<float> weights, Span<byte> pixels)
    {
        Span<float> block = stackalloc float[BlockFloats];
        Down(rows, offsets, weights, pixels, block);
    }

    /// <summary>Weighs rows into one result row through a block of a chosen size, which the layout benchmark varies.</summary>
    /// <param name="rows">The ring's channel values.</param>
    /// <param name="offsets">Where each weighted row starts in <paramref name="rows"/>.</param>
    /// <param name="weights">One weight per row.</param>
    /// <param name="pixels">The result row's bytes.</param>
    /// <param name="block">The working block, a whole number of pixels.</param>
    internal static void Down(ReadOnlySpan<float> rows, ReadOnlySpan<int> offsets, ReadOnlySpan<float> weights, Span<byte> pixels, Span<float> block)
    {
        var last = weights.Length - 1;
        if (last == 0)
        {
            Narrow(new(rows.Slice(offsets[0], pixels.Length), weights[0], default), pixels);
            return;
        }

        for (var start = 0; start < pixels.Length; start += block.Length)
        {
            var sum = block[..Math.Min(block.Length, pixels.Length - start)];
            Scale(rows.Slice(offsets[0] + start, sum.Length), weights[0], sum);
            for (var tap = 1; tap < last; tap++)
            {
                AddScaled(rows.Slice(offsets[tap] + start, sum.Length), weights[tap], sum);
            }

            // The last row is added as the block is rounded, so the block is not written and read back once more.
            Narrow(new(rows.Slice(offsets[last] + start, sum.Length), weights[last], sum), pixels.Slice(start, sum.Length));
        }
    }

    /// <summary>Clamps one pixel's channels to 0 to 255 and its colours to its alpha, then rounds to nearest.</summary>
    /// <param name="pixel">The pixel's channel values.</param>
    /// <returns>The rounded channels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<uint> Round(Vector128<float> pixel)
    {
        var clamped = Vector128.Min(Vector128.Max(pixel, Vector128<float>.Zero), Vector128.Create(ChannelMax));
        var alpha = Vector128.Shuffle(clamped, Vector128.Create(FramePixel.AlphaIndex));

        // The value is already within 0 to 255.5, so the platform's own conversion needs none of the saturating fix-ups of ConvertToInt32.
        return Vector128.ConvertToInt32Native(Vector128.Min(clamped, alpha) + Vector128.Create(Half)).AsUInt32();
    }

    /// <summary>Writes a row scaled by a weight.</summary>
    /// <param name="row">The row, a whole number of pixels.</param>
    /// <param name="weight">The weight.</param>
    /// <param name="sum">The scaled row.</param>
    internal static void Scale(ReadOnlySpan<float> row, float weight, Span<float> sum)
    {
        ref var from = ref MemoryMarshal.GetReference(row);
        ref var to = ref MemoryMarshal.GetReference(sum);
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var wide = Vector256.Create(weight);
            for (; index <= row.Length - Vector256<float>.Count; index += Vector256<float>.Count)
            {
                (wide * Vector256.LoadUnsafe(ref from, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
            }
        }

        var narrow = Vector128.Create(weight);
        for (; index < row.Length; index += Vector128<float>.Count)
        {
            (narrow * Vector128.LoadUnsafe(ref from, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
        }
    }

    /// <summary>Adds a row scaled by a weight to a sum with fused multiply-add, which rounds once so every vector width gives the same bits.</summary>
    /// <param name="row">The row, a whole number of pixels.</param>
    /// <param name="weight">The weight.</param>
    /// <param name="sum">The sum.</param>
    internal static void AddScaled(ReadOnlySpan<float> row, float weight, Span<float> sum)
    {
        ref var from = ref MemoryMarshal.GetReference(row);
        ref var to = ref MemoryMarshal.GetReference(sum);
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var wide = Vector256.Create(weight);
            for (; index <= row.Length - Vector256<float>.Count; index += Vector256<float>.Count)
            {
                Vector256.FusedMultiplyAdd(wide, Vector256.LoadUnsafe(ref from, (nuint)index), Vector256.LoadUnsafe(ref to, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
            }
        }

        var narrow = Vector128.Create(weight);
        for (; index < row.Length; index += Vector128<float>.Count)
        {
            Vector128.FusedMultiplyAdd(narrow, Vector128.LoadUnsafe(ref from, (nuint)index), Vector128.LoadUnsafe(ref to, (nuint)index)).StoreUnsafe(ref to, (nuint)index);
        }
    }

    /// <summary>
    /// Adds the last weighted row to the partial sum, or scales it alone when there is no partial sum, then rounds to bytes, keeping each
    /// channel in 0 to 255 and each colour no greater than its alpha so the result stays premultiplied.
    /// </summary>
    /// <param name="last">The last row, its weight and the partial sum, which is empty when the row is the only one.</param>
    /// <param name="pixels">The bytes, the row's length.</param>
    internal static void Narrow(in ResampleLastRow last, Span<byte> pixels)
    {
        var (row, weight, partial) = last;
        ref var from = ref MemoryMarshal.GetReference(row);
        ref var sum = ref MemoryMarshal.GetReference(partial);
        ref var to = ref MemoryMarshal.GetReference(pixels);
        var alone = partial.IsEmpty;
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var wide = Vector256.Create(weight);
            for (; index <= row.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                var secondAt = (nuint)(index + Vector256<float>.Count);
                var thirdAt = secondAt + (nuint)Vector256<float>.Count;
                var fourthAt = thirdAt + (nuint)Vector256<float>.Count;
                var first = Round(Add(wide, Vector256.LoadUnsafe(ref from, (nuint)index), ref sum, (nuint)index, alone));
                var second = Round(Add(wide, Vector256.LoadUnsafe(ref from, secondAt), ref sum, secondAt, alone));
                var third = Round(Add(wide, Vector256.LoadUnsafe(ref from, thirdAt), ref sum, thirdAt, alone));
                var fourth = Round(Add(wide, Vector256.LoadUnsafe(ref from, fourthAt), ref sum, fourthAt, alone));
                Vector256.Narrow(Vector256.Narrow(first, second), Vector256.Narrow(third, fourth)).StoreUnsafe(ref to, (nuint)index);
            }
        }

        var narrow = Vector128.Create(weight);
        for (; index < row.Length; index += FramePixel.Bytes)
        {
            var value = narrow * Vector128.LoadUnsafe(ref from, (nuint)index);
            if (!alone)
            {
                value = Vector128.FusedMultiplyAdd(narrow, Vector128.LoadUnsafe(ref from, (nuint)index), Vector128.LoadUnsafe(ref sum, (nuint)index));
            }

            var pixel = Round(value);
            for (var channel = 0; channel < FramePixel.Bytes; channel++)
            {
                pixels[index + channel] = (byte)pixel.GetElement(channel);
            }
        }
    }

    /// <summary>Adds a weighted row vector to the partial sum, or scales it alone.</summary>
    /// <param name="weight">The weight.</param>
    /// <param name="row">The row's values.</param>
    /// <param name="sum">The first partial sum value.</param>
    /// <param name="index">The offset of these values.</param>
    /// <param name="alone">Whether there is no partial sum.</param>
    /// <returns>The total.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Add(Vector256<float> weight, Vector256<float> row, ref float sum, nuint index, bool alone) =>
        alone ? weight * row : Vector256.FusedMultiplyAdd(weight, row, Vector256.LoadUnsafe(ref sum, index));

    /// <summary>Clamps two pixels' channels to 0 to 255 and their colours to their alpha, then rounds to nearest.</summary>
    /// <param name="pixels">The two pixels' channel values.</param>
    /// <returns>The rounded channels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<uint> Round(Vector256<float> pixels)
    {
        var clamped = Vector256.Min(Vector256.Max(pixels, Vector256<float>.Zero), Vector256.Create(ChannelMax));
        var alpha = Vector256.Shuffle(clamped, Vector256.Create(0x3, 0x3, 0x3, 0x3, 0x7, 0x7, 0x7, 0x7));
        return Vector256.ConvertToInt32Native(Vector256.Min(clamped, alpha) + Vector256.Create(Half)).AsUInt32();
    }
}
