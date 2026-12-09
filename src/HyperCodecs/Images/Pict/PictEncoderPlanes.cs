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
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bit position of the first byte of a pixel in a big-endian word.</summary>
    private const int LastByteShift = 24;

    /// <summary>The factor that turns the little-endian position of a byte into its distance from the big-endian position.</summary>
    private const int ReversedBytePair = 2;

    /// <summary>The byte offset of blue in a packed RGBA pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>Stores three consecutive component planes, discarding alpha.</summary>
    /// <param name="source">The packed pixels of one scan line.</param>
    /// <param name="red">Space for its red samples.</param>
    /// <param name="green">Space for its green samples.</param>
    /// <param name="blue">Space for its blue samples.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Split(ReadOnlySpan<byte> source, Span<byte> red, Span<byte> green, Span<byte> blue) =>
        Split(source, red, green, blue, Vector128.IsHardwareAccelerated);

    /// <summary>Stores three consecutive component planes, optionally sixteen samples at a time, discarding alpha.</summary>
    /// <param name="source">The packed pixels of one scan line.</param>
    /// <param name="red">Space for its red samples.</param>
    /// <param name="green">Space for its green samples.</param>
    /// <param name="blue">Space for its blue samples.</param>
    /// <param name="vectorized">Whether to separate sixteen samples at a time.</param>
    internal static void Split(ReadOnlySpan<byte> source, Span<byte> red, Span<byte> green, Span<byte> blue, bool vectorized)
    {
        var index = vectorized ? SplitVectors(source, red, green, blue) : 0;
        for (; index < red.Length; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            red[index] = source[offset];
            green[index] = source[offset + 1];
            blue[index] = source[offset + BlueOffset];
        }
    }

    /// <summary>Separates sixteen samples at a time by shifting each channel out of native-order words.</summary>
    /// <param name="source">The packed RGBA scan line.</param>
    /// <param name="red">The red plane.</param>
    /// <param name="green">The green plane.</param>
    /// <param name="blue">The blue plane.</param>
    /// <returns>The number of samples written into each plane.</returns>
    private static int SplitVectors(ReadOnlySpan<byte> source, Span<byte> red, Span<byte> green, Span<byte> blue)
    {
        var mask = Vector128.Create((uint)byte.MaxValue);
        var redShift = BytePosition(0);
        var greenShift = BytePosition(1);
        var blueShift = BytePosition(BlueOffset);
        ref var pixels = ref MemoryMarshal.GetReference(source);
        var index = 0;
        for (; index <= red.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var offset = index * ImageSize.PixelBytes;
            var first = Vector128.LoadUnsafe(ref pixels, (nuint)offset).AsUInt32();
            var second = Vector128.LoadUnsafe(ref pixels, (nuint)(offset + Vector128<byte>.Count)).AsUInt32();
            var third = Vector128.LoadUnsafe(ref pixels, (nuint)(offset + Vector256<byte>.Count)).AsUInt32();
            var fourth = Vector128.LoadUnsafe(ref pixels, (nuint)(offset + Vector256<byte>.Count + Vector128<byte>.Count)).AsUInt32();
            Narrow((first >>> redShift) & mask, (second >>> redShift) & mask, (third >>> redShift) & mask, (fourth >>> redShift) & mask)
                .StoreUnsafe(ref MemoryMarshal.GetReference(red), (nuint)index);
            Narrow((first >>> greenShift) & mask, (second >>> greenShift) & mask, (third >>> greenShift) & mask, (fourth >>> greenShift) & mask)
                .StoreUnsafe(ref MemoryMarshal.GetReference(green), (nuint)index);
            Narrow((first >>> blueShift) & mask, (second >>> blueShift) & mask, (third >>> blueShift) & mask, (fourth >>> blueShift) & mask)
                .StoreUnsafe(ref MemoryMarshal.GetReference(blue), (nuint)index);
        }

        return index;
    }

    /// <summary>Finds the bit position that a byte of a pixel occupies in a native-order word.</summary>
    /// <param name="index">The position of the byte in memory.</param>
    /// <returns>The shift that brings the byte to the low end of the word.</returns>
    private static int BytePosition(int index)
    {
        // Reading a known byte sequence tells the host byte order without a branch.
        var bigEndian = (int)(MemoryMarshal.Read<uint>([1, 0, 0, 0]) >> LastByteShift);
        return (index * ByteBits) + (bigEndian * (LastByteShift - (index * ByteBits * ReversedBytePair)));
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
