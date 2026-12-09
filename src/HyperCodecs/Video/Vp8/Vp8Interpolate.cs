// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Synthesizes fractional VP8 predictions with clipped two-pass filters.</summary>
internal static class Vp8Interpolate
{
    /// <summary>The number of taps in each phase of the interpolation kernel.</summary>
    private const int Taps = 6;

    /// <summary>The number of taps in the kernel before the integer sample position.</summary>
    private const int Before = 2;

    /// <summary>The fractional bits in the interpolation coefficients.</summary>
    private const int Precision = 7;

    /// <summary>The half-unit used to round a fixed-point interpolation result.</summary>
    private const int Round = 1 << (Precision - 1);

    /// <summary>The number of bits used for subpixel precision.</summary>
    private const int FractionBits = Vp8MotionVector.FractionBits;

    /// <summary>The mask for the fractional portion of a motion component.</summary>
    private const int FractionMask = Vp8MotionVector.FractionMask;

    /// <summary>The largest horizontally filtered prediction with vertical edge taps.</summary>
    private const int ScratchLength = Vp8Decode.MacroblockEdge * (Vp8Decode.MacroblockEdge + Taps - 1);

    /// <summary>Gets the eight phases of the six-tap VP8 interpolation filter.</summary>
    private static ReadOnlySpan<short> Bicubic =>
    [
        0, 0, 0x80, 0, 0, 0,
        0, -0x06, 0x7B, 0x0C, -1, 0,
        0x02, -0x0B, 0x6C, 0x24, -0x08, 1,
        0, -0x09, 0x5D, 0x32, -0x06, 0,
        0x03, -0x10, 0x4D, 0x4D, -0x10, 0x03,
        0, -0x06, 0x32, 0x5D, -0x09, 0,
        1, -0x08, 0x24, 0x6C, -0x0B, 0x02,
        0, -1, 0x0C, 0x7B, -0x06, 0,
    ];

    /// <summary>Gets the eight phases of the bilinear kernel, padded to six taps.</summary>
    private static ReadOnlySpan<short> Bilinear =>
    [
        0, 0, 0x80, 0, 0, 0,
        0, 0, 0x70, 0x10, 0, 0,
        0, 0, 0x60, 0x20, 0, 0,
        0, 0, 0x50, 0x30, 0, 0,
        0, 0, 0x40, 0x40, 0, 0,
        0, 0, 0x30, 0x50, 0, 0,
        0, 0, 0x20, 0x60, 0, 0,
        0, 0, 0x10, 0x70, 0, 0,
    ];

    /// <summary>Predicts one block from a same-sized reference plane, extending its outer samples.</summary>
    /// <param name="source">The reference samples.</param>
    /// <param name="target">The reconstruction destination.</param>
    /// <param name="block">The current reconstruction rectangle and plane stride.</param>
    /// <param name="vector">The motion vector in eighth-sample units.</param>
    /// <param name="bicubic">Whether to use the six-tap interpolation instead of the bilinear kernel.</param>
    internal static void Predict(ReadOnlySpan<byte> source, Span<byte> target, Vp8Block block, Vp8MotionVector vector, bool bicubic)
    {
        var x = block.X + (vector.X >> FractionBits);
        var y = block.Y + (vector.Y >> FractionBits);
        var horizontal = vector.X & FractionMask;
        var vertical = vector.Y & FractionMask;
        if ((horizontal | vertical) == 0)
        {
            Integer(source, target, block, x, y);
            return;
        }

        var taps = bicubic ? Bicubic : Bilinear;
        var horizontalTaps = taps.Slice(horizontal * Taps, Taps);
        var verticalTaps = taps.Slice(vertical * Taps, Taps);
        if (vertical == 0)
        {
            HorizontalOnly(source, target, block, x, y, horizontalTaps);
            return;
        }

        Filter(source, target, block, x, y, horizontalTaps, verticalTaps);
    }

    /// <summary>Filters taps which are guaranteed to lie inside the supplied sample storage.</summary>
    /// <param name="input">The reference samples including all filter taps.</param>
    /// <param name="output">The destination for the filtered row.</param>
    /// <param name="taps">The coefficients for the selected fractional phase.</param>
    /// <param name="first">The first sample used by the filter.</param>
    /// <param name="step">The sample increment between filter taps.</param>
    /// <param name="vector">Whether vector instructions are hardware accelerated.</param>
    internal static void Interior(ReadOnlySpan<byte> input, Span<byte> output, ReadOnlySpan<short> taps, int first, int step, bool vector)
    {
        if (vector && output.Length >= Vector64<byte>.Count)
        {
            Vp8SubpixelVectors.Filter(input, output, taps, first, step);
            return;
        }

        for (var column = 0; column < output.Length; column++)
        {
            output[column] = Dot(input, taps, first + column, step);
        }
    }

    /// <summary>Copies a reference block at integer coordinates with border extension.</summary>
    /// <param name="source">The reference samples.</param>
    /// <param name="target">The reconstruction destination.</param>
    /// <param name="block">The current reconstruction rectangle and plane stride.</param>
    /// <param name="x">The horizontal sample position.</param>
    /// <param name="y">The vertical sample position.</param>
    private static void Integer(ReadOnlySpan<byte> source, Span<byte> target, Vp8Block block, int x, int y)
    {
        var rows = source.Length / block.Stride;
        for (var row = 0; row < block.Edge; row++)
        {
            var input = source.Slice(Math.Clamp(y + row, 0, rows - 1) * block.Stride, block.Stride);
            var output = target.Slice(((block.Y + row) * block.Stride) + block.X, block.Edge);
            CopyExtended(input, output, x);
        }
    }

    /// <summary>Filters horizontally when no vertical interpolation is needed.</summary>
    /// <param name="source">The reference samples.</param>
    /// <param name="target">The reconstruction destination.</param>
    /// <param name="block">The current reconstruction rectangle and plane stride.</param>
    /// <param name="x">The horizontal sample position.</param>
    /// <param name="y">The vertical sample position.</param>
    /// <param name="taps">The fixed-point coefficients for the current filter phase.</param>
    private static void HorizontalOnly(ReadOnlySpan<byte> source, Span<byte> target, Vp8Block block, int x, int y, ReadOnlySpan<short> taps)
    {
        var rows = source.Length / block.Stride;
        for (var row = 0; row < block.Edge; row++)
        {
            var input = source.Slice(Math.Clamp(y + row, 0, rows - 1) * block.Stride, block.Stride);
            var output = target.Slice(((block.Y + row) * block.Stride) + block.X, block.Edge);
            Horizontal(input, output, x, taps);
        }
    }

    /// <summary>Filters horizontally, clips, then filters vertically from the intermediate rows.</summary>
    /// <param name="source">The reference samples.</param>
    /// <param name="target">The reconstruction destination.</param>
    /// <param name="block">The current reconstruction rectangle and plane stride.</param>
    /// <param name="x">The horizontal sample position.</param>
    /// <param name="y">The vertical sample position.</param>
    /// <param name="horizontal">The horizontal interpolation kernel or motion component.</param>
    /// <param name="vertical">The vertical interpolation kernel or motion component.</param>
    private static void Filter(ReadOnlySpan<byte> source, Span<byte> target, Vp8Block block, int x, int y, ReadOnlySpan<short> horizontal, ReadOnlySpan<short> vertical)
    {
        Span<byte> scratch = stackalloc byte[ScratchLength];
        var rows = source.Length / block.Stride;
        for (var row = 0; row < block.Edge + Taps - 1; row++)
        {
            var input = source.Slice(Math.Clamp(y + row - Before, 0, rows - 1) * block.Stride, block.Stride);
            Horizontal(input, scratch.Slice(row * block.Edge, block.Edge), x, horizontal);
        }

        for (var row = 0; row < block.Edge; row++)
        {
            var output = target.Slice(((block.Y + row) * block.Stride) + block.X, block.Edge);
            Interior(scratch, output, vertical, row * block.Edge, block.Edge, Vector128.IsHardwareAccelerated);
        }
    }

    /// <summary>Filters a row and extends the border when taps leave the valid plane.</summary>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <param name="output">The destination for the reconstructed samples or frame.</param>
    /// <param name="x">The horizontal sample position.</param>
    /// <param name="taps">The fixed-point coefficients for the current filter phase.</param>
    private static void Horizontal(ReadOnlySpan<byte> input, Span<byte> output, int x, ReadOnlySpan<short> taps)
    {
        if (taps[Before] == (1 << Precision))
        {
            CopyExtended(input, output, x);
            return;
        }

        var first = x - Before;
        if (first >= 0 && first <= input.Length - output.Length - Taps + 1)
        {
            Interior(input, output, taps, first, 1, Vector128.IsHardwareAccelerated);
            return;
        }

        for (var column = 0; column < output.Length; column++)
        {
            var sum = Round;
            for (var tap = 0; tap < Taps; tap++)
            {
                sum += input[Math.Clamp(first + column + tap, 0, input.Length - 1)] * taps[tap];
            }

            output[column] = (byte)Math.Clamp(sum >> Precision, 0, byte.MaxValue);
        }
    }

    /// <summary>Copies the interior and fills missing columns from the nearest edge.</summary>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <param name="output">The destination for the reconstructed samples or frame.</param>
    /// <param name="x">The horizontal sample position.</param>
    private static void CopyExtended(ReadOnlySpan<byte> input, Span<byte> output, int x)
    {
        if (x >= 0 && x <= input.Length - output.Length)
        {
            input.Slice(x, output.Length).CopyTo(output);
            return;
        }

        var left = Math.Clamp(-x, 0, output.Length);
        var middle = Math.Clamp(input.Length - (x + left), 0, output.Length - left);
        output[..left].Fill(input[0]);
        input.Slice(Math.Clamp(x + left, 0, input.Length), middle).CopyTo(output[left..]);
        output[(left + middle)..].Fill(input[^1]);
    }

    /// <summary>Evaluates a fixed-point kernel and clips the result to a byte sample.</summary>
    /// <param name="input">The samples or context consumed by this operation.</param>
    /// <param name="taps">The fixed-point coefficients for the current filter phase.</param>
    /// <param name="first">The first sample used by the interpolation kernel.</param>
    /// <param name="step">The sample index increment between filter taps.</param>
    /// <returns>The clipped sample.</returns>
    private static byte Dot(ReadOnlySpan<byte> input, ReadOnlySpan<short> taps, int first, int step)
    {
        var sum = Round;
        for (var index = 0; index < Taps; index++)
        {
            sum += input[first + (index * step)] * taps[index];
        }

        return (byte)Math.Clamp(sum >> Precision, 0, byte.MaxValue);
    }
}
