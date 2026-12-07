// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Copies a full-byte palette column without decoding variable-width cells or checking padding.</summary>
internal static class Jpeg2000BytePaletteColumn
{
    /// <summary>The number of gathered bytes widened to two native output vectors.</summary>
    private const int SamplesPerVector = 4;

    /// <summary>Copies one signed or unsigned byte from each palette row.</summary>
    /// <param name="values">The table starting with the requested byte in the first row.</param>
    /// <param name="destination">One native sample per table row.</param>
    /// <param name="stride">The distance between palette rows in bytes.</param>
    /// <param name="sign">The sign bit, or zero for an unsigned column.</param>
    /// <param name="token">Cancels during table expansion.</param>
    internal static void Copy(ReadOnlySpan<byte> values, Span<long> destination, int stride, int sign, CancellationToken token)
    {
        if (Vector128.IsHardwareAccelerated && stride <= Vector128<byte>.Count / SamplesPerVector)
        {
            var copied = CopyVectors(values, destination, stride, sign, token);
            values = values[(copied * stride)..];
            destination = destination[copied..];
        }

        for (var index = 0; index < destination.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            destination[index] = (values[index * stride] ^ sign) - sign;
        }
    }

    /// <summary>Gathers four entries within each bounded load and widens them to caller-owned signed samples.</summary>
    /// <param name="values">The table starting at the source column.</param>
    /// <param name="destination">One native sample per row.</param>
    /// <param name="stride">The distance between source entries.</param>
    /// <param name="sign">The sign bit or zero.</param>
    /// <param name="token">Cancels between vector groups.</param>
    /// <returns>The number of entries copied.</returns>
    private static int CopyVectors(ReadOnlySpan<byte> values, Span<long> destination, int stride, int sign, CancellationToken token)
    {
        const int LastSample = SamplesPerVector - 1;
        const byte Clear = byte.MaxValue;
        var indices = Vector128.Create(
            (byte)0,
            (byte)stride,
            (byte)(stride + stride),
            (byte)(stride * LastSample),
            Clear,
            Clear,
            Clear,
            Clear,
            Clear,
            Clear,
            Clear,
            Clear,
            Clear,
            Clear,
            Clear,
            Clear);
        var bias = Vector128.Create(sign);
        ref var source = ref MemoryMarshal.GetReference(values);
        ref var target = ref MemoryMarshal.GetReference(destination);
        var count = 0;
        var limit = Math.Min(values.Length - Vector128<byte>.Count, (destination.Length - SamplesPerVector) * stride);
        for (var offset = 0; offset <= limit; offset += SamplesPerVector * stride)
        {
            token.ThrowIfCancellationRequested();
            var packed = Vector128.Shuffle(Vector128.LoadUnsafe(ref source, (nuint)offset), indices);
            var samples = Vector128.WidenLower(Vector128.WidenLower(packed)).AsInt32();
            samples = (samples ^ bias) - bias;
            Vector128.WidenLower(samples).StoreUnsafe(ref target, (nuint)count);
            Vector128.WidenUpper(samples).StoreUnsafe(ref target, (nuint)(count + Vector128<long>.Count));
            count += SamplesPerVector;
        }

        return count;
    }
}
