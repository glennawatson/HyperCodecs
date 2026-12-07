// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Pict;

/// <summary>Separates packed RGBA8 into the three QuickDraw colour planes.</summary>
internal static class PictEncoderPlanes
{
    /// <summary>The bit position of green in a little-endian RGBA word.</summary>
    private const int GreenShift = 8;

    /// <summary>The bit position of blue in a little-endian RGBA word.</summary>
    private const int BlueShift = 16;

    /// <summary>The byte offset of blue in a packed RGBA pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>Stores three consecutive component planes, discarding alpha.</summary>
    /// <param name="source">The packed pixels of one scan line.</param>
    /// <param name="red">Space for its red samples.</param>
    /// <param name="green">Space for its green samples.</param>
    /// <param name="blue">Space for its blue samples.</param>
    internal static void Split(ReadOnlySpan<byte> source, Span<byte> red, Span<byte> green, Span<byte> blue)
    {
        var index = Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian ? SplitVectors(source, red, green, blue) : 0;
        for (; index < red.Length; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            red[index] = source[offset];
            green[index] = source[offset + 1];
            blue[index] = source[offset + BlueOffset];
        }
    }

    /// <summary>Separates sixteen samples at a time using little-endian RGBA words.</summary>
    /// <param name="source">The packed RGBA scan line.</param>
    /// <param name="red">The red plane.</param>
    /// <param name="green">The green plane.</param>
    /// <param name="blue">The blue plane.</param>
    /// <returns>The number of samples written into each plane.</returns>
    private static int SplitVectors(ReadOnlySpan<byte> source, Span<byte> red, Span<byte> green, Span<byte> blue)
    {
        var mask = Vector128.Create((uint)byte.MaxValue);
        ref var pixels = ref MemoryMarshal.GetReference(source);
        var index = 0;
        for (; index <= red.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var offset = index * ImageSize.PixelBytes;
            var first = Vector128.LoadUnsafe(ref pixels, (nuint)offset).AsUInt32();
            var second = Vector128.LoadUnsafe(ref pixels, (nuint)(offset + Vector128<byte>.Count)).AsUInt32();
            var third = Vector128.LoadUnsafe(ref pixels, (nuint)(offset + Vector256<byte>.Count)).AsUInt32();
            var fourth = Vector128.LoadUnsafe(ref pixels, (nuint)(offset + Vector256<byte>.Count + Vector128<byte>.Count)).AsUInt32();
            Narrow(first & mask, second & mask, third & mask, fourth & mask).StoreUnsafe(ref MemoryMarshal.GetReference(red), (nuint)index);
            Narrow((first >>> GreenShift) & mask, (second >>> GreenShift) & mask, (third >>> GreenShift) & mask, (fourth >>> GreenShift) & mask)
                .StoreUnsafe(ref MemoryMarshal.GetReference(green), (nuint)index);
            Narrow((first >>> BlueShift) & mask, (second >>> BlueShift) & mask, (third >>> BlueShift) & mask, (fourth >>> BlueShift) & mask)
                .StoreUnsafe(ref MemoryMarshal.GetReference(blue), (nuint)index);
        }

        return index;
    }

    /// <summary>Concatenates four low-byte vectors in pixel order.</summary>
    /// <param name="first">Four masked component samples.</param>
    /// <param name="second">The next four samples.</param>
    /// <param name="third">The third group of samples.</param>
    /// <param name="fourth">The last group of samples.</param>
    /// <returns>Sixteen component samples in order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> Narrow(Vector128<uint> first, Vector128<uint> second, Vector128<uint> third, Vector128<uint> fourth) =>
        Vector128.Narrow(Vector128.Narrow(first, second), Vector128.Narrow(third, fourth));
}
