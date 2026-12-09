// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Pict;

/// <summary>Interleaves decoded QuickDraw component planes into RGBA bytes.</summary>
internal static class PictPixelPlanes
{
    /// <summary>The byte offset of the second packed block produced by a vector.</summary>
    private const int SecondVector = 16;

    /// <summary>The byte offset of the third packed block produced by a vector.</summary>
    private const int ThirdVector = 32;

    /// <summary>The byte offset of the fourth packed block produced by a vector.</summary>
    private const int FourthVector = 48;

    /// <summary>Writes unscaled component planes using vector interleaving and a scalar tail.</summary>
    /// <param name="red">The red samples to copy.</param>
    /// <param name="green">The corresponding green samples.</param>
    /// <param name="blue">The corresponding blue samples.</param>
    /// <param name="alpha">The corresponding alpha samples, or an empty span for opaque pixels.</param>
    /// <param name="destination">The packed output, four bytes per sample.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Copy(
        ReadOnlySpan<byte> red,
        ReadOnlySpan<byte> green,
        ReadOnlySpan<byte> blue,
        ReadOnlySpan<byte> alpha,
        Span<byte> destination) => Copy(red, green, blue, alpha, destination, Vector128.IsHardwareAccelerated);

    /// <summary>Writes unscaled component planes, optionally using vector interleaving, and always finishing with a scalar tail.</summary>
    /// <param name="red">The red samples to copy.</param>
    /// <param name="green">The corresponding green samples.</param>
    /// <param name="blue">The corresponding blue samples.</param>
    /// <param name="alpha">The corresponding alpha samples, or an empty span for opaque pixels.</param>
    /// <param name="destination">The packed output, four bytes per sample.</param>
    /// <param name="vectorized">Whether to interleave sixteen samples at a time.</param>
    internal static void Copy(
        ReadOnlySpan<byte> red,
        ReadOnlySpan<byte> green,
        ReadOnlySpan<byte> blue,
        ReadOnlySpan<byte> alpha,
        Span<byte> destination,
        bool vectorized)
    {
        var index = vectorized ? CopyVectors(red, green, blue, alpha, destination) : 0;
        for (; index < red.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(
                destination[(index * ImageSize.PixelBytes)..],
                PictColor.Pack(red[index], green[index], blue[index], alpha.IsEmpty ? byte.MaxValue : alpha[index]));
        }
    }

    /// <summary>Interleaves a vector at a time from the validated equal-length color planes.</summary>
    /// <param name="red">The red samples to copy.</param>
    /// <param name="green">The corresponding green samples.</param>
    /// <param name="blue">The corresponding blue samples.</param>
    /// <param name="alpha">The corresponding alpha samples, or an empty span.</param>
    /// <param name="destination">The packed output, four bytes per sample.</param>
    /// <returns>The number of input samples processed.</returns>
    private static int CopyVectors(
        ReadOnlySpan<byte> red,
        ReadOnlySpan<byte> green,
        ReadOnlySpan<byte> blue,
        ReadOnlySpan<byte> alpha,
        Span<byte> destination)
    {
        var index = 0;
        for (; index <= red.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var redVector = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(red), (nuint)index);
            var greenVector = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(green), (nuint)index);
            var blueVector = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(blue), (nuint)index);
            var alphaVector = alpha.IsEmpty
                ? Vector128.Create(byte.MaxValue)
                : Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(alpha), (nuint)index);
            StoreVector(redVector, greenVector, blueVector, alphaVector, destination[(index * ImageSize.PixelBytes)..]);
        }

        return index;
    }

    /// <summary>Interleaves sixteen RGBA pixels from four component vectors.</summary>
    /// <param name="red">The red component vector.</param>
    /// <param name="green">The green component vector.</param>
    /// <param name="blue">The blue component vector.</param>
    /// <param name="alpha">The alpha component vector.</param>
    /// <param name="destination">The output starting at the first pixel of the block.</param>
    private static void StoreVector(
        Vector128<byte> red,
        Vector128<byte> green,
        Vector128<byte> blue,
        Vector128<byte> alpha,
        Span<byte> destination)
    {
        var lowerRedGreen = VectorZip.LowerBytes(red, green);
        var upperRedGreen = VectorZip.UpperBytes(red, green);
        var lowerBlueAlpha = VectorZip.LowerBytes(blue, alpha);
        var upperBlueAlpha = VectorZip.UpperBytes(blue, alpha);
        ref var target = ref MemoryMarshal.GetReference(destination);
        VectorZip.LowerWords(lowerRedGreen, lowerBlueAlpha).StoreUnsafe(ref target);
        VectorZip.UpperWords(lowerRedGreen, lowerBlueAlpha).StoreUnsafe(ref target, SecondVector);
        VectorZip.LowerWords(upperRedGreen, upperBlueAlpha).StoreUnsafe(ref target, ThirdVector);
        VectorZip.UpperWords(upperRedGreen, upperBlueAlpha).StoreUnsafe(ref target, FourthVector);
    }
}
