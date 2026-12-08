// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Expands unkeyed PNG scanlines two or more pixels at a time.</summary>
internal static class PngWideVectors
{
    /// <summary>The number of pixels written by a shuffle.</summary>
    private const int PixelPair = 2;

    /// <summary>Duplicates grayscale bytes into the red, green and blue words of two pixels.</summary>
    private static readonly Vector128<byte> GrayBytes =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0xFF, 0xFF);

    /// <summary>Duplicates grayscale and opacity bytes into two RGBA16 pixels.</summary>
    private static readonly Vector128<byte> GrayAlphaBytes =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x01, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x03, 0x03);

    /// <summary>Duplicates colour bytes into two RGB16 triples with space for opacity.</summary>
    private static readonly Vector128<byte> RedGreenBlueBytes =
        Vector128.Create((byte)0x00, 0x00, 0x01, 0x01, 0x02, 0x02, 0xFF, 0xFF, 0x03, 0x03, 0x04, 0x04, 0x05, 0x05, 0xFF, 0xFF);

    /// <summary>Duplicates each source byte in two eight-bit RGBA pixels.</summary>
    private static readonly Vector128<byte> RedGreenBlueAlphaBytes =
        Vector128.Create((byte)0x00, 0x00, 0x01, 0x01, 0x02, 0x02, 0x03, 0x03, 0x04, 0x04, 0x05, 0x05, 0x06, 0x06, 0x07, 0x07);

    /// <summary>Expands grayscale words into two RGB16 triples with space for opacity.</summary>
    private static readonly Vector128<byte> GrayWords =
        Vector128.Create((byte)0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0xFF, 0xFF, 0x02, 0x03, 0x02, 0x03, 0x02, 0x03, 0xFF, 0xFF);

    /// <summary>Expands grayscale and opacity words into two RGBA16 pixels.</summary>
    private static readonly Vector128<byte> GrayAlphaWords =
        Vector128.Create((byte)0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x04, 0x05, 0x04, 0x05, 0x06, 0x07);

    /// <summary>Expands two three-word RGB pixels, leaving room for opacity.</summary>
    private static readonly Vector128<byte> RedGreenBlueWords =
        Vector128.Create((byte)0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0xFF, 0xFF, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0xFF, 0xFF);

    /// <summary>Retains all byte positions of two sixteen-bit RGBA pixels before any byte-order correction.</summary>
    private static readonly Vector128<byte> RedGreenBlueAlphaWords =
        Vector128.Create((byte)0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F);

    /// <summary>Sets every fourth word to full opacity.</summary>
    private static readonly Vector128<byte> OpaqueWords =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF);

    /// <summary>Expands complete vector groups and leaves the tail for the scalar reader.</summary>
    /// <param name="source">The complete scanline.</param>
    /// <param name="target">The output starting at the first pass pixel.</param>
    /// <param name="header">The input layout.</param>
    /// <param name="step">The output distance between pixels in samples.</param>
    /// <returns>The number of converted pixels.</returns>
    internal static int Expand(ReadOnlySpan<byte> source, Span<ushort> target, PngHeader header, int step)
    {
        if (!Vector128.IsHardwareAccelerated || header.Depth < PngHeader.ByteBits)
        {
            return 0;
        }

        if (header.Color == PngHeader.RedGreenBlueAlpha && step == PngWidePixels.Channels)
        {
            return ExpandRedGreenBlueAlpha8(source, target);
        }

        var wide = header.Depth == PngHeader.WideDepth;
        var indices = ShuffleIndices(header.Color, wide);
        if (wide && BitConverter.IsLittleEndian)
        {
            indices ^= Vector128.Create((byte)1);
        }

        var opacity = header.Color is PngHeader.GrayAlpha or PngHeader.RedGreenBlueAlpha ? Vector128<byte>.Zero : OpaqueWords;
        var inputStep = PixelPair * header.FilterStride;
        return step == PngWidePixels.Channels
            ? ShufflePairs(source, target, inputStep, indices, opacity)
            : ScatterPairs(source, target, inputStep, step, indices, opacity);
    }

    /// <summary>Chooses how to expand the source bytes of two pixels into channel words.</summary>
    /// <param name="color">The grayscale, grayscale-alpha, RGB or RGBA layout.</param>
    /// <param name="wide">Whether the source stores two bytes per sample.</param>
    /// <returns>The shuffle indices in network byte order for wide samples.</returns>
    private static Vector128<byte> ShuffleIndices(int color, bool wide) => color switch
    {
        PngHeader.Gray => wide ? GrayWords : GrayBytes,
        PngHeader.GrayAlpha => wide ? GrayAlphaWords : GrayAlphaBytes,
        PngHeader.RedGreenBlue => wide ? RedGreenBlueWords : RedGreenBlueBytes,
        _ => wide ? RedGreenBlueAlphaWords : RedGreenBlueAlphaBytes,
    };

    /// <summary>Expands two pixels per shuffle, including opaque alpha when absent in the input.</summary>
    /// <param name="source">The reconstructed input samples.</param>
    /// <param name="target">The RGBA16 output samples.</param>
    /// <param name="inputStep">The bytes consumed per pixel pair.</param>
    /// <param name="indices">The source byte positions for the output pair.</param>
    /// <param name="opacity">The optional opaque alpha mask.</param>
    /// <returns>The number of converted pixels.</returns>
    private static int ShufflePairs(ReadOnlySpan<byte> source, Span<ushort> target, int inputStep, Vector128<byte> indices, Vector128<byte> opacity)
    {
        var offset = 0;
        var written = 0;
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var output = ref MemoryMarshal.GetReference(target);
        while (offset <= source.Length - Vector128<byte>.Count)
        {
            var pixels = Vector128.LoadUnsafe(ref input, (nuint)offset);
            (Vector128.Shuffle(pixels, indices) | opacity).AsUInt16().StoreUnsafe(ref output, (nuint)written);
            offset += inputStep;
            written += Vector128<ushort>.Count;
        }

        return written / PngWidePixels.Channels;
    }

    /// <summary>Expands two pixels per shuffle and writes them to their separate Adam7 positions.</summary>
    /// <param name="source">The reconstructed input samples.</param>
    /// <param name="target">The output starting at the first pass pixel.</param>
    /// <param name="inputStep">The bytes consumed per pixel pair.</param>
    /// <param name="outputStep">The distance between output pixels in samples.</param>
    /// <param name="indices">The source byte positions for the output pair.</param>
    /// <param name="opacity">The optional opaque alpha mask.</param>
    /// <returns>The number of converted pixels.</returns>
    private static int ScatterPairs(ReadOnlySpan<byte> source, Span<ushort> target, int inputStep, int outputStep, Vector128<byte> indices, Vector128<byte> opacity)
    {
        var offset = 0;
        var pixel = 0;
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var output = ref MemoryMarshal.GetReference(target);
        while (offset <= source.Length - Vector128<byte>.Count)
        {
            var group = Vector128.LoadUnsafe(ref input, (nuint)offset);
            var pair = (Vector128.Shuffle(group, indices) | opacity).AsUInt64();
            var position = pixel * outputStep;
            Unsafe.WriteUnaligned(ref Unsafe.As<ushort, byte>(ref Unsafe.Add(ref output, position)), pair.GetElement(0));
            Unsafe.WriteUnaligned(ref Unsafe.As<ushort, byte>(ref Unsafe.Add(ref output, position + outputStep)), pair.GetElement(1));
            offset += inputStep;
            pixel += PixelPair;
        }

        return pixel;
    }

    /// <summary>Fills both bytes of each output sample with the original RGBA8 byte.</summary>
    /// <param name="source">The RGBA8 scanline.</param>
    /// <param name="target">The RGBA16 output samples.</param>
    /// <returns>The number of converted pixels.</returns>
    private static int ExpandRedGreenBlueAlpha8(ReadOnlySpan<byte> source, Span<ushort> target)
    {
        var offset = 0;
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var output = ref MemoryMarshal.GetReference(target);
        for (; offset <= source.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
        {
            var pixels = Vector128.LoadUnsafe(ref input, (nuint)offset);
            var outputOffset = (nuint)offset;
            VectorZip.LowerBytes(pixels, pixels).AsUInt16().StoreUnsafe(ref output, outputOffset);
            VectorZip.UpperBytes(pixels, pixels).AsUInt16().StoreUnsafe(ref output, outputOffset + (nuint)Vector128<ushort>.Count);
        }

        return offset / PngWidePixels.Channels;
    }
}
