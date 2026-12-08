// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Loads one unsigned component tile directly from interleaved native sample bytes.</summary>
internal static class Jpeg2000PackedSamples
{
    /// <summary>The caller's packed sample argument.</summary>
    private const string SamplesArgument = "samples";

    /// <summary>Sets unused bytes of each 32-bit shuffle lane to the zero selector.</summary>
    private const uint ByteZeroMask = 0xFFFFFF00;

    /// <summary>Sets the high half of a shuffled 32-bit lane to zero.</summary>
    private const uint WordZeroMask = 0xFFFF0000;

    /// <summary>Sets the high byte of a shuffled 24-bit sample to zero.</summary>
    private const uint TripletZeroMask = 0xFF000000;

    /// <summary>Returns the byte width of one packed component.</summary>
    /// <param name="bits">The native component precision.</param>
    /// <returns>The fewest whole bytes that hold the sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SampleBytes(int bits) => ((bits - 1) / Jpeg2000SamplePrecision.ByteBits) + 1;

    /// <summary>Reads and level-shifts a tile as specified by T.800 G.1.1.</summary>
    /// <typeparam name="T">The signed coefficient storage for the selected precision.</typeparam>
    /// <param name="samples">The tightly packed raster.</param>
    /// <param name="tile">The zero-origin tile's location in the source raster.</param>
    /// <param name="channel">The component's index and byte packing.</param>
    /// <param name="target">The packed coefficient plane for the tile.</param>
    /// <param name="token">Cancels between source rows.</param>
    internal static void ReadTile<T>(ReadOnlySpan<byte> samples, Jpeg2000Bounds tile, in Jpeg2000PackedSamplesChannel channel, Span<T> target, CancellationToken token)
        where T : unmanaged
    {
        var (width, height) = tile.Size;
        var bytes = SampleBytes(channel.Precision.Bits);
        var pixelBytes = channel.Components * bytes;
        var rowBytes = channel.Width * pixelBytes;
        var offset = ((int)tile.Top * rowBytes) + ((int)tile.Left * pixelBytes);
        var packing = new Packing(bytes, pixelBytes, channel.Index * bytes, channel.Precision);
        for (var row = 0; row < height; row++)
        {
            token.ThrowIfCancellationRequested();
            var input = samples.Slice(offset, width * pixelBytes);
            var output = target.Slice(row * width, width);
            if (typeof(T) == typeof(long))
            {
                ReadWideRow(input, packing, MemoryMarshal.Cast<T, long>(output));
            }
            else
            {
                ReadRow(input, packing, MemoryMarshal.Cast<T, int>(output));
            }

            offset += rowBytes;
        }
    }

    /// <summary>Loads packed samples into wide coefficient storage and applies the unsigned level shift.</summary>
    /// <param name="source">The packed source window for a single tile row.</param>
    /// <param name="packing">The component's byte position, stride and precision.</param>
    /// <param name="target">The level-shifted coefficients.</param>
    private static void ReadWideRow(ReadOnlySpan<byte> source, in Packing packing, Span<long> target)
    {
        var midpoint = 1L << (packing.Precision.Bits - 1);
        var maximum = (1L << packing.Precision.Bits) - 1;
        var offset = packing.Offset;
        for (var index = 0; index < target.Length; index++)
        {
            var sample = ReadWideSample(source[offset..], packing.SampleBytes);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(sample, maximum, SamplesArgument);
            target[index] = sample - midpoint;
            offset += packing.PixelBytes;
        }
    }

    /// <summary>Reads a tightly packed source sample, including narrow sources for wide forward transforms.</summary>
    /// <param name="source">The bytes starting at the sample.</param>
    /// <param name="bytes">The width of each source sample.</param>
    /// <returns>The unsigned value without narrowing.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long ReadWideSample(ReadOnlySpan<byte> source, int bytes)
    {
        const int LowBits = sizeof(uint) * Jpeg2000SamplePrecision.ByteBits;
        return bytes switch
        {
            < sizeof(uint) => ReadSample(source, bytes),
            sizeof(uint) => BinaryPrimitives.ReadUInt32BigEndian(source),
            _ => ((long)source[0] << LowBits) | BinaryPrimitives.ReadUInt32BigEndian(source[1..]),
        };
    }

    /// <summary>Decodes each sample in its original precision without a raster staging buffer.</summary>
    /// <param name="source">The packed source window for a single tile row.</param>
    /// <param name="packing">Component byte offsets and numeric bounds.</param>
    /// <param name="target">The level-shifted tile row.</param>
    private static void ReadRow(ReadOnlySpan<byte> source, in Packing packing, Span<int> target)
    {
        const int MaximumVectorizedStride = 8;
        var index = BitConverter.IsLittleEndian && Vector128.IsHardwareAccelerated && packing.PixelBytes <= MaximumVectorizedStride
            ? ReadVectors(source, packing, target)
            : 0;
        var maximum = packing.Precision.Maximum;
        var center = packing.Precision.Midpoint;
        for (; index < target.Length; index++)
        {
            var offset = (index * packing.PixelBytes) + packing.Offset;
            var sample = ReadSample(source[offset..], packing.SampleBytes);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(sample, maximum, SamplesArgument);
            target[index] = sample - center;
        }
    }

    /// <summary>Reads one tightly packed big-endian sample.</summary>
    /// <param name="source">The row bytes starting at the sample.</param>
    /// <param name="bytes">The width of the sample.</param>
    /// <returns>The unsigned value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadSample(ReadOnlySpan<byte> source, int bytes) => bytes switch
    {
        1 => source[0],
        sizeof(ushort) => BinaryPrimitives.ReadUInt16BigEndian(source),
        _ => (BinaryPrimitives.ReadUInt16BigEndian(source) << Jpeg2000SamplePrecision.ByteBits) | source[sizeof(ushort)],
    };

    /// <summary>Gathers four samples and applies the unsigned shift in parallel.</summary>
    /// <param name="source">The interleaved row bytes.</param>
    /// <param name="packing">The channel byte positions and precision.</param>
    /// <param name="target">The level-shifted row.</param>
    /// <returns>The number of pixels consumed by complete vectors.</returns>
    private static int ReadVectors(ReadOnlySpan<byte> source, in Packing packing, Span<int> target)
    {
        const int Pair = 2;
        const int SingleLoadStride = 4;
        var stride = packing.PixelBytes;
        var first = packing.Offset;
        var split = stride > SingleLoadStride;
        var selectors = Vector128.Create(
            Selector(first, packing.SampleBytes),
            Selector(first + stride, packing.SampleBytes),
            split ? uint.MaxValue : Selector(first + (Pair * stride), packing.SampleBytes),
            split ? uint.MaxValue : Selector(first + (Pair * stride) + stride, packing.SampleBytes)).AsByte();
        var available = source.Length - Vector128<byte>.Count - (split ? Pair * stride : 0);
        var maximum = Vector128.Create(packing.Precision.Maximum);
        var midpoint = Vector128.Create(packing.Precision.Midpoint);
        var pixels = 0;
        var offset = 0;
        for (; offset <= available && pixels <= target.Length - Vector128<int>.Count; pixels += Vector128<int>.Count, offset += Vector128<int>.Count * stride)
        {
            var values = Vector128.Shuffle(Vector128.LoadUnsafe(in source[offset]), selectors).AsInt32();
            if (split)
            {
                var next = Vector128.Shuffle(Vector128.LoadUnsafe(in source[offset + (Pair * stride)]), selectors).AsInt32();
                values = Vector128.Create(values.GetLower(), next.GetLower());
            }

            ArgumentOutOfRangeException.ThrowIfEqual(Vector128.GreaterThanAny(values, maximum), true, SamplesArgument);
            (values - midpoint).StoreUnsafe(ref target[pixels]);
        }

        return pixels;
    }

    /// <summary>Builds a little-endian 32-bit shuffle word, reversing the native big-endian sample when needed.</summary>
    /// <param name="offset">The first byte of the source sample in the vector.</param>
    /// <param name="bytes">The sample width in bytes.</param>
    /// <returns>Four position selectors in lane order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Selector(int offset, int bytes)
    {
        var next = (uint)(offset + 1);
        return bytes switch
        {
            1 => ByteZeroMask | (uint)offset,
            sizeof(ushort) => WordZeroMask | ((uint)offset << Jpeg2000SamplePrecision.ByteBits) | next,
            _ => TripletZeroMask | ((uint)offset << Jpeg2000SamplePrecision.WordBits) | (next << Jpeg2000SamplePrecision.ByteBits) | (next + 1),
        };
    }

    /// <summary>The source stride and component subfield within each pixel.</summary>
    /// <param name="SampleBytes">The size of each component sample.</param>
    /// <param name="PixelBytes">The total byte size of a pixel.</param>
    /// <param name="Offset">The selected channel's offset within a pixel.</param>
    /// <param name="Precision">The native sample precision.</param>
    private readonly record struct Packing(int SampleBytes, int PixelBytes, int Offset, Jpeg2000SamplePrecision Precision);
}
