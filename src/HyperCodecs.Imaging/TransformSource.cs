// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>The source image a transform samples, read as float pixels with transparent pixels beyond every edge.</summary>
/// <param name="pixels">The premultiplied pixels.</param>
/// <param name="layout">The dimensions and row pitch.</param>
internal readonly ref struct TransformSource(ReadOnlySpan<byte> pixels, ImageBufferLayout layout)
{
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

    /// <summary>Reads one pixel, or a transparent pixel when it is outside the image.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The four channels as floats.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector128<float> At(int x, int y) => Contains(x, y) ? Inside(x, y) : Vector128<float>.Zero;
}
