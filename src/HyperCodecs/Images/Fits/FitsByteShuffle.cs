// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Fits;

/// <summary>Reorders byte planes of GZIP_2 (Tiled Image Convention Appendix A).</summary>
internal static class FitsByteShuffle
{
    /// <summary>Writes native samples into their big-endian byte planes for GZIP_2.</summary>
    /// <param name="native">The native sample bytes.</param>
    /// <param name="tile">The complete byte-plane destination.</param>
    /// <param name="count">The number of samples.</param>
    /// <param name="width">The sample width in bytes.</param>
    internal static void ShuffleNative(ReadOnlySpan<byte> native, Span<byte> tile, int count, int width)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            index = width == sizeof(ushort) ? SeparateWords(native, tile, count) : SeparateWide(native, tile, count, width);
        }

        for (var x = index; x < count; x++)
        {
            for (var channel = 0; channel < width; channel++)
            {
                var from = BitConverter.IsLittleEndian ? width - channel - 1 : channel;
                tile[(channel * count) + x] = native[(x * width) + from];
            }
        }
    }

    /// <summary>Unshuffles only the requested sample range from a decoded tile.</summary>
    /// <param name="tile">The full tile in most-significant-byte-plane-first order.</param>
    /// <param name="output">The first output byte for this range.</param>
    /// <param name="first">The first sample in the tile to read.</param>
    /// <param name="count">The sample count in the output row.</param>
    /// <param name="planeBytes">The distance between the tile's byte planes.</param>
    /// <param name="width">The number of bytes in a sample.</param>
    internal static void Unshuffle(ReadOnlySpan<byte> tile, Span<byte> output, int first, int count, int planeBytes, int width)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            var offset = 0;
            var vectors = Vector128<byte>.Count;
            while (count >= vectors)
            {
                Transpose(tile[first..], output[offset..], planeBytes, width);
                first += vectors;
                count -= vectors;
                offset += vectors * width;
            }

            output = output[offset..];
        }

        for (var x = 0; x < count; x++)
        {
            for (var channel = 0; channel < width; channel++)
            {
                output[(x * width) + channel] = tile[(channel * planeBytes) + first + x];
            }
        }
    }

    /// <summary>Separates 16-bit image samples directly, without the wider tile transposition workspace.</summary>
    /// <param name="native">The source sample bytes.</param>
    /// <param name="tile">The two output byte planes.</param>
    /// <param name="count">The distance between the planes.</param>
    /// <returns>The number of initial samples handled with SIMD.</returns>
    private static int SeparateWords(ReadOnlySpan<byte> native, Span<byte> tile, int count)
    {
        ref var source = ref MemoryMarshal.GetReference(native);
        ref var destination = ref MemoryMarshal.GetReference(tile);
        var firstPlane = BitConverter.IsLittleEndian ? count : 0;
        var secondPlane = BitConverter.IsLittleEndian ? 0 : count;
        var lanes = Vector128<byte>.Count;
        var index = 0;
        for (; index <= count - lanes; index += lanes)
        {
            var offset = (nuint)(index * sizeof(ushort));
            var left = Vector128.LoadUnsafe(ref source, offset);
            var right = Vector128.LoadUnsafe(ref source, offset + (nuint)lanes);
            VectorUnzip.SeparateBytes(left, right, out var first, out var second);
            first.StoreUnsafe(ref destination, (nuint)(firstPlane + index));
            second.StoreUnsafe(ref destination, (nuint)(secondPlane + index));
        }

        return index;
    }

    /// <summary>Separates groups of 32- or 64-bit samples with SIMD.</summary>
    /// <param name="native">The source sample bytes.</param>
    /// <param name="tile">The output byte planes.</param>
    /// <param name="count">The distance between the planes.</param>
    /// <param name="width">The native sample width.</param>
    /// <returns>The number of initial samples handled with SIMD.</returns>
    private static int SeparateWide(ReadOnlySpan<byte> native, Span<byte> tile, int count, int width)
    {
        var lanes = Vector128<byte>.Count;
        var index = 0;
        for (; index <= count - lanes; index += lanes)
        {
            Separate(native[(index * width)..], tile[index..], count, width);
        }

        return index;
    }

    /// <summary>Separates each byte position from sixteen native samples.</summary>
    /// <param name="native">The native source at the first sample.</param>
    /// <param name="tile">The byte planes at the matching sample index.</param>
    /// <param name="pitch">The distance between byte planes.</param>
    /// <param name="width">The sample width.</param>
    private static void Separate(ReadOnlySpan<byte> native, Span<byte> tile, int pitch, int width)
    {
        Span<Vector128<byte>> input = stackalloc Vector128<byte>[sizeof(ulong)];
        Span<Vector128<byte>> output = stackalloc Vector128<byte>[sizeof(ulong)];
        ref var source = ref MemoryMarshal.GetReference(native);
        for (var i = 0; i < width; i++)
        {
            input[i] = Vector128.LoadUnsafe(ref source, (nuint)(i * Vector128<byte>.Count));
        }

        if (width == sizeof(ulong))
        {
            UnzipGroups(input[..width], output, sizeof(uint));
            output[..width].CopyTo(input);
        }

        if (width >= sizeof(uint))
        {
            UnzipGroups(input[..width], output, sizeof(ushort));
            output[..width].CopyTo(input);
        }

        UnzipGroups(input[..width], output, 1);
        ref var destination = ref MemoryMarshal.GetReference(tile);
        for (var channel = 0; channel < width; channel++)
        {
            var target = BitConverter.IsLittleEndian ? width - channel - 1 : channel;
            output[channel].StoreUnsafe(ref destination, (nuint)(target * pitch));
        }
    }

    /// <summary>Separates lanes within each group while preserving pixel order within a lane.</summary>
    /// <param name="input">The interleaved vectors.</param>
    /// <param name="output">The output scratch vectors.</param>
    /// <param name="unit">The width of one interleaved unit.</param>
    private static void UnzipGroups(ReadOnlySpan<Vector128<byte>> input, Span<Vector128<byte>> output, int unit)
    {
        var groupSize = unit + unit;
        for (var group = 0; group < input.Length; group += groupSize)
        {
            for (var index = 0; index < unit; index++)
            {
                var next = group + index + index;
                VectorUnzip.Separate(input[next], input[next + 1], unit, out output[group + index], out output[group + unit + index]);
            }
        }
    }

    /// <summary>Transposes sixteen 2-, 4-, or 8-byte samples with the shared vector zip primitives.</summary>
    /// <param name="planes">The tile beginning at the first sample in the first byte plane.</param>
    /// <param name="output">The start of the sixteen output samples.</param>
    /// <param name="pitch">The distance between byte planes.</param>
    /// <param name="width">The number of bytes per sample.</param>
    private static void Transpose(ReadOnlySpan<byte> planes, Span<byte> output, int pitch, int width)
    {
        Span<Vector128<byte>> slots = stackalloc Vector128<byte>[sizeof(ulong)];
        var lanes = slots[..width];
        ref var source = ref MemoryMarshal.GetReference(planes);
        for (var channel = 0; channel < width; channel++)
        {
            lanes[channel] = Vector128.LoadUnsafe(ref source, (nuint)(channel * pitch));
        }

        ZipPairs(lanes);
        if (width >= sizeof(uint))
        {
            ZipQuads(lanes);
        }

        if (width == sizeof(ulong))
        {
            ZipOctets(lanes);
        }

        ref var destination = ref MemoryMarshal.GetReference(output);
        for (var group = 0; group < width; group++)
        {
            lanes[group].StoreUnsafe(ref destination, (nuint)(group * Vector128<byte>.Count));
        }
    }

    /// <summary>Interleaves pairs of byte planes.</summary>
    /// <param name="lanes">The tile's byte planes.</param>
    private static void ZipPairs(Span<Vector128<byte>> lanes)
    {
        for (var i = 0; i < lanes.Length; i += sizeof(ushort))
        {
            var left = lanes[i];
            var right = lanes[i + 1];
            lanes[i] = VectorZip.LowerBytes(left, right);
            lanes[i + 1] = VectorZip.UpperBytes(left, right);
        }
    }

    /// <summary>Interleaves adjacent pairs into four-byte samples.</summary>
    /// <param name="lanes">The paired byte planes.</param>
    private static void ZipQuads(Span<Vector128<byte>> lanes)
    {
        const int UpperLeft = 1;
        const int LowerRight = 2;
        const int UpperRight = 3;
        for (var i = 0; i < lanes.Length; i += sizeof(uint))
        {
            var leftLow = lanes[i];
            var leftHigh = lanes[i + UpperLeft];
            var rightLow = lanes[i + LowerRight];
            var rightHigh = lanes[i + UpperRight];
            lanes[i] = VectorZip.LowerWords(leftLow, rightLow);
            lanes[i + UpperLeft] = VectorZip.UpperWords(leftLow, rightLow);
            lanes[i + LowerRight] = VectorZip.LowerWords(leftHigh, rightHigh);
            lanes[i + UpperRight] = VectorZip.UpperWords(leftHigh, rightHigh);
        }
    }

    /// <summary>Interleaves pairs of four-byte groups into eight-byte samples.</summary>
    /// <param name="lanes">The four-byte groups and the output slots.</param>
    private static void ZipOctets(Span<Vector128<byte>> lanes)
    {
        const int Second = 1;
        const int Third = 2;
        const int Fourth = 3;
        var right0 = lanes[sizeof(uint)];
        var right1 = lanes[sizeof(uint) + Second];
        var right2 = lanes[sizeof(uint) + Third];
        ZipOctet(lanes, lanes[Fourth], lanes[sizeof(uint) + Fourth], Fourth);
        ZipOctet(lanes, lanes[Third], right2, Third);
        ZipOctet(lanes, lanes[Second], right1, Second);
        ZipOctet(lanes, lanes[0], right0, 0);
    }

    /// <summary>Places two vector halves at the corresponding positions in a group of eight.</summary>
    /// <param name="lanes">The complete output group.</param>
    /// <param name="left">The first four bytes of the samples.</param>
    /// <param name="right">The last four bytes of the samples.</param>
    /// <param name="group">The group of four samples.</param>
    private static void ZipOctet(Span<Vector128<byte>> lanes, Vector128<byte> left, Vector128<byte> right, int group)
    {
        lanes[group + group] = VectorZip.LowerDoubleWords(left, right);
        lanes[group + group + 1] = VectorZip.UpperDoubleWords(left, right);
    }
}
