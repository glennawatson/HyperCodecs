// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Fits;

/// <summary>Writes lossless integer RICE_1 tiles from FITS Tiled Image Compression section 6.1.</summary>
internal static class FitsRiceEncoder
{
    /// <summary>Bounds the encoded size by allowing every block to use full-width residuals.</summary>
    /// <param name="bytes">The raw byte length.</param>
    /// <param name="width">The number of bytes per sample.</param>
    /// <returns>The required output capacity.</returns>
    internal static int Bound(int bytes, int width)
    {
        var blocks = FitsTileGrid.Count(bytes / width, FitsRiceFormat.DefaultBlockSize);
        var headerBits = (long)blocks * FitsRiceFormat.ForWidth(width).HeaderBits;
        var headerBytes = (headerBits + FitsRiceFormat.ByteBits - 1) / FitsRiceFormat.ByteBits;
        return checked(bytes + width + (int)headerBytes);
    }

    /// <summary>Writes a tile from native integer sample bits without an endian-conversion buffer.</summary>
    /// <param name="source">The nonempty native tile.</param>
    /// <param name="output">The bounded compressed output buffer.</param>
    /// <param name="width">The byte width of each sample.</param>
    /// <param name="token">Cancels compression between blocks.</param>
    /// <returns>The number of encoded bytes.</returns>
    internal static int Encode(ReadOnlySpan<byte> source, Span<byte> output, int width, CancellationToken token)
    {
        var format = FitsRiceFormat.ForWidth(width);
        var writer = new MostSignificantBitWriter(output);
        var previous = ReadNative(source, width);
        writer.Write(previous, format.SampleBits);
        Span<uint> residuals = stackalloc uint[FitsRiceFormat.DefaultBlockSize];
        var blockBytes = FitsRiceFormat.DefaultBlockSize * width;
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var bytes = Math.Min(source.Length, blockBytes);
            var values = residuals[..(bytes / width)];
            var total = FoldDifferences(source[..bytes], values, width, format.SampleBits, ref previous);
            WriteBlock(ref writer, values, total, format);
            source = source[bytes..];
        }

        return writer.Complete();
    }

    /// <summary>Computes folded modular differences and their sum to choose a Rice order.</summary>
    /// <param name="source">The native samples in this block.</param>
    /// <param name="residuals">Destination for unsigned folded differences.</param>
    /// <param name="width">The byte width of each sample.</param>
    /// <param name="sampleBits">The number of significant bits of each sample.</param>
    /// <param name="previous">The preceding sample, updated to the last sample in this block.</param>
    /// <returns>The sum of the folded residuals.</returns>
    private static ulong FoldDifferences(ReadOnlySpan<byte> source, Span<uint> residuals, int width, int sampleBits, ref uint previous)
    {
        if (Vector128.IsHardwareAccelerated && width == sizeof(short) && residuals.Length == FitsRiceFormat.DefaultBlockSize)
        {
            return FitsRiceShorts.Fold(source, residuals, ref previous);
        }

        var extend = FitsRiceFormat.WordBits - sampleBits;
        var total = 0UL;
        foreach (ref var residual in residuals)
        {
            var value = ReadNative(source, width);
            var delta = unchecked((int)((value - previous) << extend)) >> extend;
            residual = unchecked((uint)((delta << 1) ^ (delta >> (FitsRiceFormat.WordBits - 1))));
            total += residual;
            previous = value;
            source = source[width..];
        }

        return total;
    }

    /// <summary>Writes a constant block, a Rice payload, or full-width coded differences.</summary>
    /// <param name="writer">The tile bitstream.</param>
    /// <param name="values">The folded differences.</param>
    /// <param name="total">The sum used to estimate the optimal Rice order.</param>
    /// <param name="format">The block framing.</param>
    private static void WriteBlock(scoped ref MostSignificantBitWriter writer, scoped ReadOnlySpan<uint> values, ulong total, FitsRiceFormat format)
    {
        if (total == 0)
        {
            writer.Write(0, format.HeaderBits);
            return;
        }

        var order = BitOperations.Log2((uint)(total / (uint)values.Length) >> 1);
        if (order + 1 >= format.Direct || RiceExceedsDirect(values, total, order, format.SampleBits))
        {
            writer.Write(format.Direct, format.HeaderBits);
            foreach (var value in values)
            {
                writer.Write(value, format.SampleBits);
            }

            return;
        }

        writer.Write((uint)order + 1, format.HeaderBits);
        WriteRice(ref writer, values, order);
    }

    /// <summary>Checks the exact size so a Rice-coded block never exceeds the direct bound.</summary>
    /// <param name="values">The folded differences.</param>
    /// <param name="total">The sum of the folded differences.</param>
    /// <param name="order">The number of remainder bits in each Rice symbol.</param>
    /// <param name="sampleBits">The width of a direct symbol.</param>
    /// <returns>Whether a direct block is shorter.</returns>
    private static bool RiceExceedsDirect(ReadOnlySpan<uint> values, ulong total, int order, int sampleBits)
    {
        var budget = (sampleBits - order - 1) * values.Length;
        if ((total >> order) <= (uint)budget)
        {
            return false;
        }

        foreach (var value in values)
        {
            var quotient = value >> order;
            if (quotient > (uint)budget)
            {
                return true;
            }

            budget -= (int)quotient;
        }

        return false;
    }

    /// <summary>Appends unary quotients and binary remainders.</summary>
    /// <param name="writer">The tile bitstream.</param>
    /// <param name="values">The folded differences.</param>
    /// <param name="order">The number of remainder bits.</param>
    private static void WriteRice(scoped ref MostSignificantBitWriter writer, scoped ReadOnlySpan<uint> values, int order)
    {
        var terminator = 1U << order;
        var mask = terminator - 1;
        foreach (var value in values)
        {
            var quotient = (int)(value >> order);
            var size = quotient + order + 1;
            if (size > FitsRiceFormat.WordBits)
            {
                writer.WriteZeros(quotient);
                size = order + 1;
            }

            writer.Write(terminator | (value & mask), size);
        }
    }

    /// <summary>Reads native sample bits without converting to FITS byte order.</summary>
    /// <param name="bytes">The current sample position.</param>
    /// <param name="width">The byte width of one sample.</param>
    /// <returns>The low bits of the native sample.</returns>
    private static uint ReadNative(ReadOnlySpan<byte> bytes, int width) => width switch
    {
        sizeof(byte) => bytes[0],
        sizeof(short) => MemoryMarshal.Read<ushort>(bytes),
        _ => MemoryMarshal.Read<uint>(bytes),
    };
}
