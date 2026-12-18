// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Reuses the small set of gray colours in compact samples before expanding them to blue-green-red-alpha.</summary>
internal static class IccPackedGrayRows
{
    /// <summary>The most colours representable in the compact workspace.</summary>
    internal const int MaximumCodes = 16;

    /// <summary>The shift of the opacity byte in one little-endian blue-green-red-alpha word.</summary>
    private const int AlphaShift = 24;

    /// <summary>Identifies each of a byte's bits in packed wire order.</summary>
    private static readonly Vector256<uint> BitMasks = Vector256.Create(0x80U, 0x40U, 0x20U, 0x10U, 0x08U, 0x04U, 0x02U, 1U);

    /// <summary>Expands one validated low-bit-depth row, converting each possible used level only once.</summary>
    /// <param name="row">The validated samples, decode ranges and opacity.</param>
    /// <param name="output">The blue-green-red-alpha byte row.</param>
    /// <param name="transform">The device grayscale profile and tone curve.</param>
    /// <param name="adjustment">The selected connection-space adjustment.</param>
    /// <param name="samples">The validated sample cursor.</param>
    /// <param name="token">Cancels rendering.</param>
    [SkipLocalsInit]
    internal static void Write(
        scoped IccPackedRow row,
        Span<byte> output,
        scoped in IccMatrixTransform transform,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
        scoped ref IccPackedSamples samples,
        CancellationToken token)
    {
        Span<uint> table = stackalloc uint[MaximumCodes];
        for (var index = 0; index < samples.CodeCount; index++)
        {
            var color = transform.EvaluateGray(samples.Normalize(index, 0));
            table[index] = IccSrgb.PackBlueGreenRedAlpha(adjustment.Apply(color), 0);
        }

        if (row.BitsPerComponent == 1 && row.Opacity.IsEmpty && Vector256.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            WriteBinary(row, output, table[0], table[1], token);
            return;
        }

        var opacity = row.Opacity;
        for (var pixelIndex = 0; pixelIndex < row.PixelCount; pixelIndex++)
        {
            token.ThrowIfCancellationRequested();
            var alpha = opacity.IsEmpty ? byte.MaxValue : opacity[pixelIndex];
            BinaryPrimitives.WriteUInt32LittleEndian(output, table[samples.ReadCode()] | ((uint)alpha << AlphaShift));
            output = output[sizeof(uint)..];
        }
    }

    /// <summary>Expands eight binary luminances at a time, excluding the end-of-row pad bits.</summary>
    /// <param name="row">The validated opaque one-bit row.</param>
    /// <param name="output">The blue-green-red-alpha byte row.</param>
    /// <param name="zero">The BGR code for a zero bit.</param>
    /// <param name="one">The BGR code for a one bit.</param>
    /// <param name="token">Cancels rendering.</param>
    private static void WriteBinary(scoped IccPackedRow row, Span<byte> output, uint zero, uint one, CancellationToken token)
    {
        const uint Opaque = (uint)byte.MaxValue << AlphaShift;
        var low = Vector256.Create(zero | Opaque);
        var high = Vector256.Create(one | Opaque);
        var count = Vector256<uint>.Count;
        var complete = Math.DivRem(row.PixelCount, count, out var remainder);
        for (var index = 0; index < complete; index++)
        {
            token.ThrowIfCancellationRequested();
            var bits = Vector256.Create((uint)row.Samples[index]) & BitMasks;
            var mask = Vector256.Equals(bits, BitMasks);
            Vector256.ConditionalSelect(mask, high, low).AsByte().StoreUnsafe(ref MemoryMarshal.GetReference(output));
            output = output[Vector256<byte>.Count..];
        }

        if (remainder != 0)
        {
            WriteBinaryTail(row.Samples[complete], output, remainder, zero | Opaque, one | Opaque);
        }
    }

    /// <summary>Writes only the remaining meaningful bits of the last source byte.</summary>
    /// <param name="source">The byte containing the remaining samples.</param>
    /// <param name="output">The final output span.</param>
    /// <param name="count">The number of samples before the unused pad bits.</param>
    /// <param name="zero">The blue-green-red-alpha code for zero.</param>
    /// <param name="one">The blue-green-red-alpha code for one.</param>
    private static void WriteBinaryTail(byte source, Span<byte> output, int count, uint zero, uint one)
    {
        const int HighBit = 0x80;
        var bit = HighBit;
        for (var index = 0; index < count; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output, (source & bit) == 0 ? zero : one);
            output = output[sizeof(uint)..];
            bit >>= 1;
        }
    }
}
