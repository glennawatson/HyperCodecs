// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>The source image a transform samples, read as float pixels with transparent pixels beyond every edge.</summary>
/// <param name="pixels">The premultiplied pixels.</param>
/// <param name="layout">The dimensions and row pitch.</param>
[DebuggerDisplay("TransformSource Layout {Layout}")]
internal readonly ref struct TransformSource(ReadOnlySpan<byte> pixels, ImageBufferLayout layout)
{
    /// <summary>The bits of the fixed-point weights.</summary>
    private const int FixedShift = 8;

    /// <summary>One in the fixed-point weights.</summary>
    private const int FixedOne = 1 << FixedShift;

    /// <summary>Half of one, added to round.</summary>
    private const int FixedHalf = FixedOne >> 1;

    /// <summary>The bits of the first pixel in a two-pixel load.</summary>
    private const int FirstPixelBits = 32;

    /// <summary>Gets the premultiplied pixels.</summary>
    internal ReadOnlySpan<byte> Pixels { get; } = pixels;

    /// <summary>Gets the dimensions and row pitch.</summary>
    internal ImageBufferLayout Layout { get; } = layout;

    /// <summary>Gets whether a pixel is inside the image.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>Whether it is.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Contains(int x, int y) => (uint)x < (uint)Layout.Size.Width && (uint)y < (uint)Layout.Size.Height;

    /// <summary>Reads one pixel known to be inside the image as its four bytes.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The pixel's bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint Word(int x, int y) =>
        Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref MemoryMarshal.GetReference(Pixels), (y * Layout.Stride) + (x * FramePixel.Bytes)));

    /// <summary>Reads one pixel known to be inside the image.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The four channels as floats.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector128<float> Inside(int x, int y) =>
        Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalarUnsafe(Word(x, y)).AsByte())).AsInt32());

    /// <summary>Reads a pixel and the one to its right, both known to be inside the image, as one load.</summary>
    /// <param name="x">The left column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The two pixels as floats.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TransformPair Pair(int x, int y)
    {
        var bytes = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref MemoryMarshal.GetReference(Pixels), (y * Layout.Stride) + (x * FramePixel.Bytes)));
        var wide = Vector128.WidenLower(Vector128.CreateScalarUnsafe(bytes).AsByte());
        return new(Vector128.ConvertToSingle(Vector128.WidenLower(wide).AsInt32()), Vector128.ConvertToSingle(Vector128.WidenUpper(wide).AsInt32()));
    }

    /// <summary>Reads four pixels in a row, all known to be inside the image, as one 16-byte load.</summary>
    /// <param name="x">The left column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The first two pixels and the last two, each as eight floats.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TransformQuad Quad(int x, int y)
    {
        var bytes = Vector128.LoadUnsafe(ref Unsafe.Add(ref MemoryMarshal.GetReference(Pixels), (y * Layout.Stride) + (x * FramePixel.Bytes)));
        var first = Vector256.WidenLower(Vector128.WidenLower(bytes).ToVector256Unsafe());
        var second = Vector256.WidenLower(Vector128.WidenUpper(bytes).ToVector256Unsafe());
        return new(Vector256.ConvertToSingle(first.AsInt32()), Vector256.ConvertToSingle(second.AsInt32()));
    }

    /// <summary>Reads one pixel, or a transparent pixel when it is outside the image.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The four channels as floats.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector128<float> At(int x, int y) => Contains(x, y) ? Inside(x, y) : Vector128<float>.Zero;

    /// <summary>
    /// Blends the four pixels around a point, all inside the image, in 8-bit fixed point: the upper and lower pairs are blended
    /// across together in one 16-bit operation, then the two results down.
    /// </summary>
    /// <param name="x">The left column.</param>
    /// <param name="y">The upper row.</param>
    /// <param name="across">The share of the right column, 0 to 256.</param>
    /// <param name="down">The share of the lower row, 0 to 256.</param>
    /// <returns>The blended pixel's bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint BilinearInside(int x, int y, int across, int down)
    {
        ref var at = ref Unsafe.Add(ref MemoryMarshal.GetReference(Pixels), (y * Layout.Stride) + (x * FramePixel.Bytes));
        var upper = Unsafe.ReadUnaligned<ulong>(ref at);
        var lower = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref at, Layout.Stride));

        // Each vector holds the upper row's pixel in lanes 0-3 and the lower row's in lanes 4-7, so one multiply-add and shift blends
        // both rows across. A weighted sum of two bytes with weights totalling 256 fits 16 bits, and rounding a convex blend keeps
        // colour within alpha.
        var left = Vector128.WidenLower(Vector128.Create((uint)upper, (uint)lower, 0, 0).AsByte());
        var right = Vector128.WidenLower(Vector128.Create((uint)(upper >> FirstPixelBits), (uint)(lower >> FirstPixelBits), 0, 0).AsByte());
        var rows = Blend(left, right, (ushort)across);
        var bottom = Vector128.Create(rows.AsUInt64().GetElement(1)).AsUInt16();
        var blended = Blend(rows, bottom, (ushort)down);
        return Vector128.Narrow(blended, blended).AsUInt32().ToScalar();
    }

    /// <summary>Blends two sets of channels with an 8-bit weight, rounding.</summary>
    /// <param name="from">The first channels, 0 to 255.</param>
    /// <param name="to">The second channels, 0 to 255.</param>
    /// <param name="weight">The share of the second, 0 to 256.</param>
    /// <returns>The blended channels, 0 to 255.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<ushort> Blend(Vector128<ushort> from, Vector128<ushort> to, ushort weight)
    {
        var sum = (from * Vector128.Create((ushort)(FixedOne - weight))) + (to * Vector128.Create(weight)) + Vector128.Create((ushort)FixedHalf);
        return Vector128.ShiftRightLogical(sum, FixedShift);
    }
}
