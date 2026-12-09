// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Narrows consecutive native eight-bit samples and packs common channel layouts with SIMD.</summary>
internal static class Jpeg2000DirectRows
{
    /// <summary>The row index of the third output channel.</summary>
    private const int Third = 2;

    /// <summary>The width of an aligned pair of output positions.</summary>
    private const int Pair = 2;

    /// <summary>The ratio between the full sixteen-bit and eight-bit unsigned ranges.</summary>
    private const int WideToByte = ushort.MaxValue / byte.MaxValue;

    /// <summary>Writes full-resolution byte rows with three or four channels.</summary>
    /// <param name="rows">The decoded samples and channel routing.</param>
    /// <param name="y">The reference row to copy.</param>
    /// <param name="channels">The logical channels in output order.</param>
    /// <param name="destination">The exact packed row destination.</param>
    /// <param name="token">Cancels copying.</param>
    /// <returns>Whether this is a supported vector layout and the entire row was written.</returns>
    internal static bool TryWrite(Jpeg2000SampleRows rows, int y, ReadOnlySpan<int> channels, Span<byte> destination, CancellationToken token)
    {
        var width = rows.Size.Width;
        if (width < Vector128<byte>.Count || channels.Length is not (PackedRedGreenBlueSamples.PixelBytes or ImageSize.PixelBytes))
        {
            return false;
        }

        var first = rows.GetChannel(channels[0], y);
        var second = rows.GetChannel(channels[1], y);
        var third = rows.GetChannel(channels[Third], y);
        if (!first.IsContiguousByte(width) || !second.IsContiguousByte(width) || !third.IsContiguousByte(width))
        {
            return false;
        }

        var fourChannels = channels.Length == ImageSize.PixelBytes;
        var fourth = fourChannels ? rows.GetChannel(channels[^1], y) : default;
        if (fourChannels && !fourth.IsContiguousByte(width))
        {
            return false;
        }

        WriteColor(first, second, third, fourth, destination, channels.Length, token);
        return true;
    }

    /// <summary>Writes a consecutive gray or opacity row.</summary>
    /// <param name="channel">The decoded byte channel.</param>
    /// <param name="destination">The exact row destination.</param>
    /// <param name="token">Cancels copying.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteGray(Jpeg2000RowChannel channel, Span<byte> destination, CancellationToken token) =>
        WriteGraySamples(channel.Samples, new((int)channel.Bias, (int)channel.Maximum), destination, token);

    /// <summary>Writes a registered row without per-column coordinate arithmetic for uniform widths.</summary>
    /// <param name="channel">The registered samples and placement.</param>
    /// <param name="destination">The exact row destination.</param>
    /// <param name="token">Cancels copying.</param>
    /// <returns>Whether the row could be written with consecutive or duplicated blocks.</returns>
    internal static bool TryWriteRegisteredGray(Jpeg2000RowChannel channel, Span<byte> destination, CancellationToken token)
    {
        if (!Vector128.IsHardwareAccelerated || channel.Maximum is not (byte.MaxValue or ushort.MaxValue) || !channel.Palette.IsEmpty || channel.Samples.IsEmpty)
        {
            return false;
        }

        var range = new ByteRange((int)channel.Bias, (int)channel.Maximum);
        if (channel.IsUnitSpacing)
        {
            WriteShiftedGray(channel.Samples, channel.Registration.UnitOrigin, range, destination, token);
            return true;
        }

        if (!channel.IsAlignedPair(destination.Length))
        {
            return false;
        }

        WritePairedGray(channel.Samples, range, destination, token);
        return true;
    }

    /// <summary>Copies a consecutive interior and repeats the first and last native values outside it.</summary>
    /// <param name="samples">The native grayscale row.</param>
    /// <param name="first">The unclipped native coordinate at the first output byte.</param>
    /// <param name="range">The native unsigned bias and maximum.</param>
    /// <param name="destination">The exact row destination.</param>
    /// <param name="token">Cancels copying.</param>
    private static void WriteShiftedGray(ReadOnlySpan<int> samples, long first, ByteRange range, Span<byte> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var prefix = (int)Math.Clamp(-first, 0, destination.Length);
        var sourceStart = (int)Math.Clamp(first, 0, samples.Length);
        var count = Math.Min(destination.Length - prefix, samples.Length - sourceStart);
        destination[..prefix].Fill(GrayByte(samples[0], range));
        WriteGraySamples(samples.Slice(sourceStart, count), range, destination.Slice(prefix, count), token);
        destination[(prefix + count)..].Fill(GrayByte(samples[^1], range));
    }

    /// <summary>Narrows native grayscale values and repeats each in two adjacent output positions.</summary>
    /// <param name="samples">The native grayscale row.</param>
    /// <param name="range">The native unsigned bias and maximum.</param>
    /// <param name="destination">The exact row destination.</param>
    /// <param name="token">Cancels copying.</param>
    private static void WritePairedGray(ReadOnlySpan<int> samples, ByteRange range, Span<byte> destination, CancellationToken token)
    {
        var block = Vector128<byte>.Count * Pair;
        ref var start = ref MemoryMarshal.GetReference(samples);
        var x = 0;
        for (; x <= destination.Length - block; x += block)
        {
            Jpeg2000RowWriter.CheckCancellation(x, token);
            var values = ReadBlock(ref Unsafe.Add(ref start, x / Pair), range);
            VectorZip.LowerBytes(values, values).StoreUnsafe(ref destination[x]);
            VectorZip.UpperBytes(values, values).StoreUnsafe(ref destination[x + Vector128<byte>.Count]);
        }

        for (; x < destination.Length; x++)
        {
            destination[x] = GrayByte(samples[x / Pair], range);
        }
    }

    /// <summary>Writes the consecutive part of a native grayscale row.</summary>
    /// <param name="samples">The native samples to narrow.</param>
    /// <param name="range">The native unsigned bias and maximum.</param>
    /// <param name="destination">The output with one byte per sample.</param>
    /// <param name="token">Cancels copying.</param>
    private static void WriteGraySamples(ReadOnlySpan<int> samples, ByteRange range, Span<byte> destination, CancellationToken token)
    {
        ref var start = ref MemoryMarshal.GetReference(samples);
        var x = 0;
        for (; x <= destination.Length - Vector128<byte>.Count; x += Vector128<byte>.Count)
        {
            Jpeg2000RowWriter.CheckCancellation(x, token);
            ReadBlock(ref Unsafe.Add(ref start, x), range).StoreUnsafe(ref destination[x]);
        }

        for (; x < destination.Length; x++)
        {
            destination[x] = GrayByte(samples[x], range);
        }
    }

    /// <summary>Clamps a native sample and normalizes the full eight-bit or sixteen-bit range.</summary>
    /// <param name="value">The native code.</param>
    /// <param name="range">The native unsigned bias and maximum.</param>
    /// <returns>The normalized byte.</returns>
    private static byte GrayByte(int value, ByteRange range)
    {
        var sample = Math.Clamp((long)value + range.Bias, 0, range.Maximum);
        return (byte)(range.Maximum == byte.MaxValue ? sample : (sample + (WideToByte >> 1)) / WideToByte);
    }

    /// <summary>Narrows and interleaves a three- or four-channel row.</summary>
    /// <param name="first">The first logical channel.</param>
    /// <param name="second">The second logical channel.</param>
    /// <param name="third">The third logical channel.</param>
    /// <param name="fourth">The optional fourth logical channel.</param>
    /// <param name="destination">The exact packed destination.</param>
    /// <param name="stride">Bytes per packed pixel.</param>
    /// <param name="token">Cancels copying.</param>
    private static void WriteColor(
        Jpeg2000RowChannel first,
        Jpeg2000RowChannel second,
        Jpeg2000RowChannel third,
        Jpeg2000RowChannel fourth,
        Span<byte> destination,
        int stride,
        CancellationToken token)
    {
        const int BlockBytes = 64;
        Span<byte> temporary = stackalloc byte[BlockBytes];
        var fourChannels = stride == ImageSize.PixelBytes;
        var width = destination.Length / stride;
        var firstRange = new ByteRange((int)first.Bias, byte.MaxValue);
        var secondRange = new ByteRange((int)second.Bias, byte.MaxValue);
        var thirdRange = new ByteRange((int)third.Bias, byte.MaxValue);
        var fourthRange = new ByteRange((int)fourth.Bias, byte.MaxValue);
        ref var firstStart = ref MemoryMarshal.GetReference(first.Samples);
        ref var secondStart = ref MemoryMarshal.GetReference(second.Samples);
        ref var thirdStart = ref MemoryMarshal.GetReference(third.Samples);
        ref var fourthStart = ref MemoryMarshal.GetReference(fourth.Samples);
        var x = 0;
        for (; x <= width - Vector128<byte>.Count; x += Vector128<byte>.Count)
        {
            Jpeg2000RowWriter.CheckCancellation(x, token);
            var block = destination[(x * stride)..];
            var firstBytes = ReadBlock(ref Unsafe.Add(ref firstStart, x), firstRange);
            var secondBytes = ReadBlock(ref Unsafe.Add(ref secondStart, x), secondRange);
            var thirdBytes = ReadBlock(ref Unsafe.Add(ref thirdStart, x), thirdRange);
            if (fourChannels)
            {
                PlanarRedGreenBlueAlpha8.WriteBlock(block, firstBytes, secondBytes, thirdBytes, ReadBlock(ref Unsafe.Add(ref fourthStart, x), fourthRange));
            }
            else
            {
                PlanarRedGreenBlueAlpha8.WriteBlock(temporary, firstBytes, secondBytes, thirdBytes, Vector128<byte>.Zero);
                PackedRedGreenBlueSamples.Copy(temporary, block[..(Vector128<byte>.Count * PackedRedGreenBlueSamples.PixelBytes)], false, true);
            }
        }

        WriteTail(first, x, destination, stride);
        WriteTail(second, x, destination[1..], stride);
        WriteTail(third, x, destination[Third..], stride);
        if (fourChannels)
        {
            WriteTail(fourth, x, destination[PackedRedGreenBlueSamples.PixelBytes..], stride);
        }
    }

    /// <summary>Writes the few samples that do not fill a vector.</summary>
    /// <param name="channel">The decoded byte channel.</param>
    /// <param name="x">The index of the first remaining pixel.</param>
    /// <param name="destination">The output span beginning at the first sample of this channel.</param>
    /// <param name="stride">The number of bytes per pixel.</param>
    private static void WriteTail(Jpeg2000RowChannel channel, int x, Span<byte> destination, int stride)
    {
        var width = ((destination.Length - 1) / stride) + 1;
        for (; x < width; x++)
        {
            destination[x * stride] = (byte)Math.Clamp(channel.Samples[x] + channel.Bias, 0, byte.MaxValue);
        }
    }

    /// <summary>Loads and narrows sixteen consecutive native samples, with rounding for sixteen-bit inputs.</summary>
    /// <param name="start">The first sample of a complete block.</param>
    /// <param name="range">The unsigned bias and maximum of the native channel.</param>
    /// <returns>The normalized byte vector.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> ReadBlock(ref int start, ByteRange range)
    {
        var bias = Vector128.Create(range.Bias);
        var lower = -bias;
        var upper = Vector128.Create(range.Maximum) - bias;
        var first = ReadClamped(ref start, 0, lower, upper) + bias;
        var second = ReadClamped(ref start, (nuint)Vector128<int>.Count, lower, upper) + bias;
        var third = ReadClamped(ref start, (nuint)Vector128<short>.Count, lower, upper) + bias;
        var fourth = ReadClamped(ref start, (nuint)(Vector128<short>.Count + Vector128<int>.Count), lower, upper) + bias;
        return range.Maximum == byte.MaxValue
            ? Vector128.Narrow(Vector128.Narrow(first, second), Vector128.Narrow(third, fourth)).AsByte()
            : Vector128.Narrow(Vector128.Narrow(RoundWide(first), RoundWide(second)), Vector128.Narrow(RoundWide(third), RoundWide(fourth))).AsByte();
    }

    /// <summary>Rounds unsigned sixteen-bit magnitudes by dividing by 257 using two shifts.</summary>
    /// <param name="input">Clamped samples from zero to 65535.</param>
    /// <returns>Rounded samples from zero to 255.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> RoundWide(Vector128<int> input)
    {
        var rounded = input + Vector128.Create(WideToByte >> 1);
        return (rounded - (rounded >> Jpeg2000SamplePrecision.ByteBits)) >> Jpeg2000SamplePrecision.ByteBits;
    }

    /// <summary>Clamps signed lanes before adding the bias so that even out-of-range inputs cannot wrap.</summary>
    /// <param name="source">The first sample in the vector group.</param>
    /// <param name="offset">The offset of this vector group.</param>
    /// <param name="lower">The minimum native sample.</param>
    /// <param name="upper">The maximum native sample.</param>
    /// <returns>The clipped native lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> ReadClamped(ref int source, nuint offset, Vector128<int> lower, Vector128<int> upper) =>
        Vector128.Clamp(Vector128.LoadUnsafe(ref source, offset), lower, upper);

    /// <summary>Describes how to map one native sample range to unsigned bytes.</summary>
    /// <param name="Bias">The amount added to shift the lower bound to zero.</param>
    /// <param name="Maximum">The maximum value after adding the bias.</param>
    private readonly record struct ByteRange(int Bias, int Maximum);
}
