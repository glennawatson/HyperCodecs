// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Packs grayscale values or palette indices most significant sample first (PNG §7.2).</summary>
internal static class PngPackedSamples
{
    /// <summary>The number of bits in a two-bit sample.</summary>
    private const int PairDepth = 1 << (int)PngGrayscaleDepth.Two;

    /// <summary>The number of bits in a four-bit sample.</summary>
    private const int NibbleDepth = 1 << (int)PngGrayscaleDepth.Four;

    /// <summary>The pass step that can be gathered by unzipping two vectors.</summary>
    private const int EvenStride = 2;

    /// <summary>Reverses the sample positions within each of two packed bits bytes.</summary>
    private static readonly Vector128<byte> BitOrder =
        Vector128.Create((byte)0x07, 0x06, 0x05, 0x04, 0x03, 0x02, 0x01, 0x00, 0x0F, 0x0E, 0x0D, 0x0C, 0x0B, 0x0A, 0x09, 0x08);

    /// <summary>Loads complete sample vectors without dispatching inside the packing loops.</summary>
    private interface ISampleBlock
    {
        /// <summary>Loads one block of selected samples.</summary>
        /// <param name="source">The source samples.</param>
        /// <param name="index">The first selected sample index within the reduced row.</param>
        /// <returns>The samples in row order.</returns>
        static abstract Vector128<byte> Load(ReadOnlySpan<byte> source, int index);
    }

    /// <summary>Packs one block, writing zeros to the unused bits at the end of a scanline.</summary>
    /// <param name="source">The input row starting at the first selected sample.</param>
    /// <param name="destination">The exact packed byte count for the selected samples.</param>
    /// <param name="stride">The distance between selected samples.</param>
    /// <param name="pixelCount">The number of actual samples, excluding any pad bits.</param>
    /// <param name="depth">The bits written for each sample.</param>
    internal static void Copy(ReadOnlySpan<byte> source, Span<byte> destination, int stride, int pixelCount, int depth)
    {
        var written = 0;
        if (Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            written = stride switch
            {
                1 => PackVectors<DenseSamples>(source, destination, pixelCount, depth),
                EvenStride => PackVectors<EvenSamples>(source, destination, Math.Min(pixelCount, source.Length / EvenStride), depth),
                _ => 0,
            };
        }

        var pixelsPerByte = PngHeader.ByteBits / depth;
        var index = written * pixelsPerByte;
        for (var output = written; output < destination.Length; output++)
        {
            var end = Math.Min(index + pixelsPerByte, pixelCount);
            var shift = PngHeader.ByteBits - depth;
            var value = 0;
            for (; index < end; index++)
            {
                value |= source[index * stride] << shift;
                shift -= depth;
            }

            destination[output] = (byte)value;
        }
    }

    /// <summary>Packs complete SIMD groups without staging the selected samples.</summary>
    /// <typeparam name="T">Loads either contiguous or alternating samples.</typeparam>
    /// <param name="source">The input samples in scanline order.</param>
    /// <param name="destination">The output block.</param>
    /// <param name="samples">The number of samples that can be loaded in complete vectors.</param>
    /// <param name="depth">The sample depth.</param>
    /// <returns>The number of complete output bytes.</returns>
    private static int PackVectors<T>(ReadOnlySpan<byte> source, Span<byte> destination, int samples, int depth)
        where T : struct, ISampleBlock => depth switch
        {
            1 => PackBits<T>(source, destination, samples),
            PairDepth => PackPairs<T>(source, destination, samples),
            _ => PackNibbles<T>(source, destination, samples),
        };

    /// <summary>Extracts two packed bytes at a time from sixteen binary samples.</summary>
    /// <typeparam name="T">Loads the selected samples.</typeparam>
    /// <param name="source">The source samples.</param>
    /// <param name="destination">The output block.</param>
    /// <param name="samples">The samples available in complete vectors.</param>
    /// <returns>The number of output bytes written.</returns>
    private static int PackBits<T>(ReadOnlySpan<byte> source, Span<byte> destination, int samples)
        where T : struct, ISampleBlock
    {
        var width = Vector128<byte>.Count;
        var index = 0;
        var output = 0;
        for (; index <= samples - width; index += width)
        {
            var ordered = Vector128.Shuffle(T.Load(source, index), BitOrder);
            var bits = Vector128.ExtractMostSignificantBits(Vector128.Equals(ordered, Vector128.Create((byte)1)));
            BinaryPrimitives.WriteUInt16LittleEndian(destination[output..], (ushort)bits);
            output += sizeof(ushort);
        }

        return output;
    }

    /// <summary>Packs four two-bit samples per byte.</summary>
    /// <typeparam name="T">Loads the selected samples.</typeparam>
    /// <param name="source">The source samples.</param>
    /// <param name="destination">The output block.</param>
    /// <param name="samples">The samples available in complete vectors.</param>
    /// <returns>The number of output bytes written.</returns>
    private static int PackPairs<T>(ReadOnlySpan<byte> source, Span<byte> destination, int samples)
        where T : struct, ISampleBlock
    {
        var width = Vector128<byte>.Count;
        var firstHalf = width + width;
        var batch = firstHalf + firstHalf;
        var output = 0;
        for (var index = 0; index <= samples - batch; index += batch)
        {
            var first = Vector128.Narrow(Quads(T.Load(source, index)), Quads(T.Load(source, index + width)));
            var second = Vector128.Narrow(Quads(T.Load(source, index + firstHalf)), Quads(T.Load(source, index + firstHalf + width)));
            Vector128.Narrow(first, second).StoreUnsafe(ref MemoryMarshal.GetReference(destination), (nuint)output);
            output += width;
        }

        return output;
    }

    /// <summary>Packs two four-bit samples per byte.</summary>
    /// <typeparam name="T">Loads the selected samples.</typeparam>
    /// <param name="source">The source samples.</param>
    /// <param name="destination">The output block.</param>
    /// <param name="samples">The samples available in complete vectors.</param>
    /// <returns>The number of output bytes written.</returns>
    private static int PackNibbles<T>(ReadOnlySpan<byte> source, Span<byte> destination, int samples)
        where T : struct, ISampleBlock
    {
        var width = Vector128<byte>.Count;
        var batch = width + width;
        var output = 0;
        for (var index = 0; index <= samples - batch; index += batch)
        {
            var first = Pair(T.Load(source, index), NibbleDepth);
            var second = Pair(T.Load(source, index + width), NibbleDepth);
            Vector128.Narrow(first, second).StoreUnsafe(ref MemoryMarshal.GetReference(destination), (nuint)output);
            output += width;
        }

        return output;
    }

    /// <summary>Packs adjacent samples into the low byte of each word on a little-endian host.</summary>
    /// <param name="samples">The byte-sized values.</param>
    /// <param name="depth">The bits written for each value.</param>
    /// <returns>The packed pairs.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Pair(Vector128<byte> samples, int depth)
    {
        var words = samples.AsUInt16();
        return ((words & Vector128.Create((ushort)byte.MaxValue)) << depth) | (words >>> PngHeader.ByteBits);
    }

    /// <summary>Places four consecutive two-bit samples in the low byte of each lane.</summary>
    /// <param name="samples">The byte-sized values.</param>
    /// <returns>The packed groups of four.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> Quads(Vector128<byte> samples)
    {
        var pairs = Pair(samples, PairDepth).AsUInt32();
        return ((pairs & Vector128.Create((uint)ushort.MaxValue)) << NibbleDepth) | (pairs >>> PngHeader.WideDepth);
    }

    /// <summary>Loads contiguous samples.</summary>
    private readonly struct DenseSamples : ISampleBlock
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<byte> ISampleBlock.Load(ReadOnlySpan<byte> source, int index) =>
            Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)index);
    }

    /// <summary>Gathers alternating samples without copying them through scratch.</summary>
    private readonly struct EvenSamples : ISampleBlock
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector128<byte> ISampleBlock.Load(ReadOnlySpan<byte> source, int index)
        {
            ref var start = ref MemoryMarshal.GetReference(source);
            var offset = (nuint)(index * EvenStride);
            var first = Vector128.LoadUnsafe(ref start, offset);
            var second = Vector128.LoadUnsafe(ref start, offset + (nuint)Vector128<byte>.Count);
            return VectorUnzip.EvenLanes(first, second);
        }
    }
}
