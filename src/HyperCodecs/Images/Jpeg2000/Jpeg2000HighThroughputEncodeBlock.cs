// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Codes a code-block as a single T.814 high throughput set holding one cleanup pass at bit-plane zero.</summary>
internal static class Jpeg2000HighThroughputEncodeBlock
{
    /// <summary>The deepest subband coded with 32-bit MagSgn values, which the 32-bit decoder also accepts.</summary>
    internal const int MaximumBitPlanes = 22;

    /// <summary>The deepest subband the 64-bit high throughput decoder accepts.</summary>
    internal const int MaximumWideBitPlanes = Jpeg2000HighThroughputBlock.MaximumWideBitPlanes;

    /// <summary>The largest padded plane: a 4-by-1024 block needs 7 columns by 1025 rows.</summary>
    private const int MaximumPaddedArea = 0x1C07;

    /// <summary>The bit position of the binary32 exponent field.</summary>
    private const int FloatExponentShift = 23;

    /// <summary>The shift that moves a 32-bit sign bit to the least significant position.</summary>
    private const int SignShift = 31;

    /// <summary>The shift that moves a 64-bit sign bit to the least significant position.</summary>
    private const int WideSignShift = 63;

    /// <summary>The binary32 exponent bias less one, so 1.0 maps to an exponent of one.</summary>
    private const int FloatExponentBase = 126;

    /// <summary>Encodes the block's quantization indices without loss.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The quantized coefficient plane.</param>
    /// <param name="stride">The plane's row distance.</param>
    /// <param name="band">The clipped code-block and its subband precision.</param>
    /// <param name="target">Space for the cleanup segment.</param>
    /// <param name="token">Cancels between quad rows.</param>
    /// <returns>The packet contribution: one coded plane, so that the zero bit-plane count is Mb - 1, or nothing for an all-zero block.</returns>
    /// <exception cref="NotSupportedException">The subband is deeper than the high throughput decoder supports.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An index needs more magnitude bits than the subband declares.</exception>
    [SkipLocalsInit]
    internal static Jpeg2000EncodePacketBlock Write<T>(ReadOnlySpan<T> source, int stride, in Jpeg2000TileBand band, Span<byte> target, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var nominal = band.Quantization.BitPlanes;
        if (nominal > MaximumBitPlanes)
        {
            return WriteWide(source, stride, band, target, token);
        }

        var area = Jpeg2000HighThroughputEncodePadding.Area(band.Width, band.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(area, MaximumPaddedArea, nameof(band));
        Span<int> exponentStorage = stackalloc int[MaximumPaddedArea];
        Span<int> codeStorage = stackalloc int[MaximumPaddedArea];
        var plane = new Jpeg2000HighThroughputEncodePlane<int>(exponentStorage[..area], codeStorage[..area], band.Width, band.Height);
        if (!Prepare(source, stride, band, plane))
        {
            return new(nominal, 0, 0);
        }

        var length = Jpeg2000HighThroughputCleanupEncoder.Encode(plane, target, token);
        return new(nominal, 1, length);
    }

    /// <summary>Converts 64-bit indices to exponents and MagSgn values (T.814 F.1 and F.2).</summary>
    /// <param name="values">The signed indices, replaced by their MagSgn values.</param>
    /// <param name="exponents">Receives the exponents.</param>
    /// <returns>The bitwise OR of the magnitudes, whose highest bit is that of the largest magnitude.</returns>
    internal static long Transform(Span<long> values, Span<int> exponents)
    {
        var any = 0L;
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            var magnitude = Math.Abs(value);
            exponents[index] = magnitude == 0 ? 0 : BitOperations.Log2((ulong)((magnitude << 1) - 1)) + 1;
            values[index] = ((magnitude - 1) << 1) | (long)((ulong)value >> WideSignShift);
            any |= magnitude;
        }

        return any;
    }

    /// <summary>Converts indices to exponents and MagSgn values (T.814 F.1 and F.2).</summary>
    /// <param name="values">The signed indices, replaced by their MagSgn values.</param>
    /// <param name="exponents">Receives the exponents.</param>
    /// <returns>The bitwise OR of the magnitudes, whose highest bit is that of the largest magnitude.</returns>
    internal static int Transform(Span<int> values, Span<int> exponents)
    {
        var index = 0;
        var any = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var found = Vector256<int>.Zero;
            for (; index <= values.Length - Vector256<int>.Count; index += Vector256<int>.Count)
            {
                var value = Vector256.LoadUnsafe(ref values[index]);
                var magnitude = Vector256.Abs(value);

                // 2|x| - 1 is below 2^23 for every subband this path accepts, so its binary32 exponent is exact and equals its bit length.
                var spread = Vector256.ConvertToSingle((magnitude << 1) - Vector256<int>.One).AsInt32();
                var exponent = ((spread >>> FloatExponentShift) - Vector256.Create(FloatExponentBase)) & ~Vector256.Equals(magnitude, Vector256<int>.Zero);
                (((magnitude - Vector256<int>.One) << 1) | (value >>> SignShift)).StoreUnsafe(ref values[index]);
                exponent.StoreUnsafe(ref exponents[index]);
                found |= magnitude;
            }

            var half = found.GetLower() | found.GetUpper();
            var quarter = half.GetLower() | half.GetUpper();
            any = quarter.GetElement(0) | quarter.GetElement(1);
        }

        for (; index < values.Length; index++)
        {
            var value = values[index];
            var magnitude = Math.Abs(value);
            exponents[index] = magnitude == 0 ? 0 : BitOperations.Log2((uint)((magnitude << 1) - 1)) + 1;
            values[index] = ((magnitude - 1) << 1) | (int)((uint)value >> SignShift);
            any |= magnitude;
        }

        return any;
    }

    /// <summary>Encodes a subband deeper than 22 bits with 64-bit MagSgn values in pooled storage.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <param name="source">The quantized coefficient plane.</param>
    /// <param name="stride">The plane's row distance.</param>
    /// <param name="band">The clipped code-block and its subband precision.</param>
    /// <param name="target">Space for the cleanup segment.</param>
    /// <param name="token">Cancels between quad rows.</param>
    /// <returns>The packet contribution.</returns>
    /// <exception cref="NotSupportedException">The subband is deeper than the 64-bit high throughput decoder supports.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An index needs more magnitude bits than the subband declares.</exception>
    private static Jpeg2000EncodePacketBlock WriteWide<T>(ReadOnlySpan<T> source, int stride, in Jpeg2000TileBand band, Span<byte> target, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
    {
        var nominal = band.Quantization.BitPlanes;
        if (nominal > MaximumWideBitPlanes)
        {
            throw new NotSupportedException("JPEG 2000 HT encoding supports subbands of at most 60 magnitude bits.");
        }

        var area = Jpeg2000HighThroughputEncodePadding.Area(band.Width, band.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(area, MaximumPaddedArea, nameof(band));
        var exponents = ArrayPool<int>.Shared.Rent(area);
        var codes = ArrayPool<long>.Shared.Rent(area);
        try
        {
            var plane = new Jpeg2000HighThroughputEncodePlane<long>(exponents.AsSpan(0, area), codes.AsSpan(0, area), band.Width, band.Height);
            return Prepare(source, stride, band, plane) ? new(nominal, 1, Jpeg2000HighThroughputCleanupEncoder.Encode(plane, target, token)) : new(nominal, 0, 0);
        }
        finally
        {
            ArrayPool<long>.Shared.Return(codes);
            ArrayPool<int>.Shared.Return(exponents);
        }
    }

    /// <summary>Fills the padded plane from the coefficient rectangle.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TCode">The MagSgn value type.</typeparam>
    /// <param name="source">The quantized coefficient plane.</param>
    /// <param name="stride">The plane's row distance.</param>
    /// <param name="band">The block rectangle.</param>
    /// <param name="plane">The padded destination.</param>
    /// <returns>Whether any index is nonzero.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An index needs more magnitude bits than the subband declares.</exception>
    private static bool Prepare<T, TCode>(ReadOnlySpan<T> source, int stride, in Jpeg2000TileBand band, Jpeg2000HighThroughputEncodePlane<TCode> plane)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
        where TCode : unmanaged, IBinaryInteger<TCode>
    {
        var exponents = plane.Exponents;
        var width = band.Width;
        exponents[..plane.Stride].Clear();
        var offset = (band.Top * stride) + band.Left;
        var any = 0L;
        for (var row = 0; row < band.Height; row++)
        {
            var start = plane.RowStart(row);
            exponents[start - 1] = 0;
            exponents.Slice(start + width, Jpeg2000HighThroughputEncodePadding.RightPadding).Clear();
            var values = plane.Codes.Slice(start, width);
            Load(source.Slice(offset + (row * stride), width), values);
            any |= typeof(TCode) == typeof(int)
                ? Transform(MemoryMarshal.Cast<TCode, int>(values), exponents.Slice(start, width))
                : Transform(MemoryMarshal.Cast<TCode, long>(values), exponents.Slice(start, width));
        }

        if ((band.Height & 1) != 0)
        {
            exponents.Slice(plane.RowStart(band.Height) - 1, plane.Stride).Clear();
        }

        // Like the Part 1 coder, refuse a magnitude of 2^Mb or more, which the declared zero bit-planes cannot describe.
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((ulong)any, 1UL << band.Quantization.BitPlanes, nameof(source));
        return any != 0;
    }

    /// <summary>Widens or copies one row of indices.</summary>
    /// <typeparam name="T">The signed coefficient type.</typeparam>
    /// <typeparam name="TCode">The MagSgn value type.</typeparam>
    /// <param name="source">The source row.</param>
    /// <param name="target">The MagSgn row.</param>
    private static void Load<T, TCode>(ReadOnlySpan<T> source, Span<TCode> target)
        where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
        where TCode : unmanaged, IBinaryInteger<TCode>
    {
        if (typeof(T) == typeof(TCode))
        {
            MemoryMarshal.Cast<T, TCode>(source).CopyTo(target);
            return;
        }

        for (var column = 0; column < source.Length; column++)
        {
            target[column] = TCode.CreateTruncating(source[column]);
        }
    }
}
