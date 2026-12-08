// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video;

/// <summary>Converts high-precision sample planes to an 8-bit preview without buffering whole planes.</summary>
internal static class LumaChromaWidePreview
{
    /// <summary>The number of luma samples staged before each color conversion.</summary>
    private const int Block = 64;

    /// <summary>One staging block for each of the three planes.</summary>
    private const int ScratchLength = Block + Block + Block;

    /// <summary>Converts the picture to packed blue, green, red and alpha bytes.</summary>
    /// <param name="frame">The high-precision decoded picture.</param>
    /// <param name="matrix">The conversion weights.</param>
    /// <param name="blueGreenRedAlpha">Receives the converted pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">The output is too short.</exception>
    internal static void ToBlueGreenRedAlpha(VideoFrame frame, in ColorMatrix matrix, Span<byte> blueGreenRedAlpha)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(blueGreenRedAlpha.Length, frame.Width * frame.Height * sizeof(int), nameof(blueGreenRedAlpha));
        var pixels = MemoryMarshal.Cast<byte, int>(blueGreenRedAlpha);
        Span<byte> bytes = stackalloc byte[ScratchLength];
        var luma = bytes[..Block];
        var blue = bytes.Slice(Block, Block);
        var red = bytes[(Block + Block)..];
        var shift = frame.BitsPerSample - VideoFrame.ByteSampleBits;
        for (var row = 0; row < frame.Height; row++)
        {
            var lumaStart = row * frame.Width;
            var chromaStart = (row >> frame.VerticalChromaShift) * frame.ChromaWidth;
            for (var x = 0; x < frame.Width; x += Block)
            {
                var length = Math.Min(Block, frame.Width - x);
                var chromaLength = ((length - 1) >> frame.HorizontalChromaShift) + 1;
                var source = chromaStart + (x >> frame.HorizontalChromaShift);
                Narrow(frame.Y16.AsSpan(lumaStart + x, length), luma, shift);
                Narrow(frame.U16.AsSpan(source, chromaLength), blue, shift);
                Narrow(frame.V16.AsSpan(source, chromaLength), red, shift);
                Convert(luma[..length], blue[..chromaLength], red[..chromaLength], matrix, pixels.Slice(lumaStart + x, length), frame.HorizontalChromaShift);
            }
        }
    }

    /// <summary>Runs the existing color kernel on one normalized block.</summary>
    /// <param name="y">The luma bytes.</param>
    /// <param name="u">The Cb bytes.</param>
    /// <param name="v">The Cr bytes.</param>
    /// <param name="matrix">The conversion weights.</param>
    /// <param name="pixels">The converted pixels.</param>
    /// <param name="horizontalShift">The chroma subsampling exponent.</param>
    private static void Convert(ReadOnlySpan<byte> y, ReadOnlySpan<byte> u, ReadOnlySpan<byte> v, in ColorMatrix matrix, Span<int> pixels, int horizontalShift)
    {
        if (horizontalShift == 0)
        {
            LumaChromaConverter.ConvertFullChromaRow(y, u, v, matrix, pixels);
        }
        else
        {
            LumaChromaConverter.ConvertRow(y, u, v, matrix, pixels);
        }
    }

    /// <summary>Keeps the most significant bits of each source sample.</summary>
    /// <param name="source">The native precision samples.</param>
    /// <param name="target">The normalized preview samples.</param>
    /// <param name="shift">The low bits to drop.</param>
    private static void Narrow(ReadOnlySpan<ushort> source, Span<byte> target, int shift)
    {
        var x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; x <= source.Length - Vector128<byte>.Count; x += Vector128<byte>.Count)
            {
                var low = Vector128.Create(source[x..]) >> shift;
                var high = Vector128.Create(source[(x + Vector128<ushort>.Count)..]) >> shift;
                Vector128.Narrow(low, high).CopyTo(target[x..]);
            }
        }

        for (; x < source.Length; x++)
        {
            target[x] = (byte)(source[x] >> shift);
        }
    }
}
