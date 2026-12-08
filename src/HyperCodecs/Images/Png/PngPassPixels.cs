// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Gathers PNG samples and converts renderer pixels before filtering.</summary>
internal static class PngPassPixels
{
    /// <summary>The stride that can be compacted by taking the even vector lanes.</summary>
    private const int EvenStride = 2;

    /// <summary>The number of output pixels gathered by each vector load.</summary>
    private const int TripletsPerWindow = 2;

    /// <summary>The byte count of a 16-bit RGB pixel.</summary>
    private const int WideRedGreenBlueBytes = PackedRedGreenBlueSamples.PixelBytes * sizeof(ushort);

    /// <summary>The first two selected triplets from an RGB24 window.</summary>
    private static readonly Vector128<byte> RedGreenBlueTripletsLow =
        Vector128.Create((byte)0x00, 0x01, 0x02, 0x06, 0x07, 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>The last two selected triplets from an RGB24 window.</summary>
    private static readonly Vector128<byte> RedGreenBlueTripletsHigh =
        Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x06, 0x07, 0x08, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>The first two selected triplets from a BGRX8 window, reordered into RGB.</summary>
    private static readonly Vector128<byte> BlueGreenRedUnusedTripletsLow =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0x0A, 0x09, 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>The last two selected triplets from a BGRX8 window, reordered into RGB.</summary>
    private static readonly Vector128<byte> BlueGreenRedUnusedTripletsHigh =
        Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x02, 0x01, 0x00, 0x0A, 0x09, 0x08, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>Copies the pixels of one pass block to contiguous scratch.</summary>
    /// <param name="source">The source row starting at the first sampled pixel.</param>
    /// <param name="destination">The exact space to fill with packed pixels.</param>
    /// <param name="stride">The distance between selected pixels.</param>
    /// <param name="layout">The source sample order.</param>
    /// <param name="pixelBytes">The number of bytes in an output pixel.</param>
    internal static void Copy(ReadOnlySpan<byte> source, Span<byte> destination, int stride, PngInputLayout layout, int pixelBytes)
    {
        switch (layout)
        {
            case PngInputLayout.BlueGreenRedUnused8:
            {
                CopyBlueGreenRedUnused(source, destination, stride);
                break;
            }

            case PngInputLayout.PremultipliedBlueGreenRedAlpha8:
            {
                CopyBlueGreenRedAlpha(source, destination, stride);
                break;
            }

            default:
            {
                Gather(source, destination, stride, pixelBytes);
                break;
            }
        }
    }

    /// <summary>Writes native 16-bit samples in PNG's network byte order (§7.2).</summary>
    /// <param name="source">The row starting at the first sampled pixel.</param>
    /// <param name="destination">The exact output block.</param>
    /// <param name="stride">The distance between selected pixels.</param>
    /// <param name="pixelBytes">The pixel size in bytes.</param>
    internal static void CopyWords(ReadOnlySpan<byte> source, Span<byte> destination, int stride, int pixelBytes)
    {
        if (stride != 1)
        {
            Gather(source, destination, stride, pixelBytes);
            source = destination;
        }

        BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, ushort>(source[..destination.Length]), MemoryMarshal.Cast<byte, ushort>(destination));
    }

    /// <summary>Gathers complete pixels without changing their layout.</summary>
    /// <param name="source">The input beginning at the first selected pixel.</param>
    /// <param name="destination">The exact output area.</param>
    /// <param name="stride">The distance between input pixels.</param>
    /// <param name="pixelBytes">The pixel size in bytes.</param>
    private static void Gather(ReadOnlySpan<byte> source, Span<byte> destination, int stride, int pixelBytes)
    {
        if (pixelBytes == sizeof(byte))
        {
            CopyLanes(source, destination, stride);
            return;
        }

        if (pixelBytes == sizeof(ushort))
        {
            CopyLanes(MemoryMarshal.Cast<byte, ushort>(source), MemoryMarshal.Cast<byte, ushort>(destination), stride);
            return;
        }

        if (pixelBytes == sizeof(uint))
        {
            CopyLanes(MemoryMarshal.Cast<byte, uint>(source), MemoryMarshal.Cast<byte, uint>(destination), stride);
            return;
        }

        if (pixelBytes == sizeof(ulong))
        {
            CopyLanes(MemoryMarshal.Cast<byte, ulong>(source), MemoryMarshal.Cast<byte, ulong>(destination), stride);
            return;
        }

        if (pixelBytes != WideRedGreenBlueBytes)
        {
            CopyTriplets(source, destination, stride, PackedRedGreenBlueSamples.PixelBytes, blueGreenRedUnused: false);
            return;
        }

        var step = stride * WideRedGreenBlueBytes;
        var input = 0;
        for (var output = 0; output < destination.Length; output += WideRedGreenBlueBytes)
        {
            source.Slice(input, WideRedGreenBlueBytes).CopyTo(destination[output..]);
            input += step;
        }
    }

    /// <summary>Converts to straight alpha as required by PNG (2003) §6.2.</summary>
    /// <param name="source">The first selected pixel through the end of the scanline.</param>
    /// <param name="destination">The exact output area for the selected pixels.</param>
    /// <param name="stride">The distance between input pixels.</param>
    private static void CopyBlueGreenRedAlpha(ReadOnlySpan<byte> source, Span<byte> destination, int stride)
    {
        if (stride != 1)
        {
            CopyLanes(MemoryMarshal.Cast<byte, uint>(source), MemoryMarshal.Cast<byte, uint>(destination), stride);
            source = destination;
        }

        PremultipliedBlueGreenRedAlpha.ConvertRow(source[..destination.Length], destination, Vector128.IsHardwareAccelerated);
    }

    /// <summary>Writes RGB channels from opaque BGR pixels with an unused fourth byte.</summary>
    /// <param name="source">The first selected pixel through the end of the scanline.</param>
    /// <param name="destination">The exact output area for the selected pixels.</param>
    /// <param name="stride">The distance between input pixels.</param>
    private static void CopyBlueGreenRedUnused(ReadOnlySpan<byte> source, Span<byte> destination, int stride)
    {
        if (stride == 1)
        {
            var sourceBytes = (destination.Length / PackedRedGreenBlueSamples.PixelBytes) * ImageSize.PixelBytes;
            PackedRedGreenBlueSamples.Copy(source[..sourceBytes], destination, blueGreenRed: true, Vector128.IsHardwareAccelerated);
            return;
        }

        CopyTriplets(source, destination, stride, ImageSize.PixelBytes, blueGreenRedUnused: true);
    }

    /// <summary>Gathers three colour bytes from each selected pixel.</summary>
    /// <param name="source">The input beginning at the first selected pixel.</param>
    /// <param name="destination">The exact packed RGB output area.</param>
    /// <param name="stride">The distance between input pixels.</param>
    /// <param name="pixelBytes">The input pixel size in bytes.</param>
    /// <param name="blueGreenRedUnused">Whether the input colour order is reversed.</param>
    private static void CopyTriplets(ReadOnlySpan<byte> source, Span<byte> destination, int stride, int pixelBytes, bool blueGreenRedUnused)
    {
        const int Blue = PackedRedGreenBlueSamples.PixelBytes - 1;
        var redOffset = blueGreenRedUnused ? Blue : 0;
        var blueOffset = Blue - redOffset;
        var step = stride * pixelBytes;
        if (stride == EvenStride && Vector128.IsHardwareAccelerated)
        {
            var copied = CopyEvenTriplets(source, destination, step, blueGreenRedUnused);
            source = source[((copied / PackedRedGreenBlueSamples.PixelBytes) * step)..];
            destination = destination[copied..];
        }

        var input = 0;
        for (var output = 0; output < destination.Length; output += PackedRedGreenBlueSamples.PixelBytes)
        {
            destination[output] = source[input + redOffset];
            destination[output + 1] = source[input + 1];
            destination[output + Blue] = source[input + blueOffset];
            input += step;
        }
    }

    /// <summary>Gathers four RGB triplets from pairs of alternating source pixels.</summary>
    /// <param name="source">The input beginning at the first selected pixel.</param>
    /// <param name="destination">The exact packed RGB output area.</param>
    /// <param name="step">The byte distance between selected input pixels.</param>
    /// <param name="blueGreenRedUnused">Whether the source uses blue-first four-byte pixels.</param>
    /// <returns>The number of complete RGB bytes copied.</returns>
    private static int CopyEvenTriplets(ReadOnlySpan<byte> source, Span<byte> destination, int step, bool blueGreenRedUnused)
    {
        const int BatchPixels = TripletsPerWindow + TripletsPerWindow;
        const int OutputBytes = BatchPixels * PackedRedGreenBlueSamples.PixelBytes;
        var lowMask = blueGreenRedUnused ? BlueGreenRedUnusedTripletsLow : RedGreenBlueTripletsLow;
        var highMask = blueGreenRedUnused ? BlueGreenRedUnusedTripletsHigh : RedGreenBlueTripletsHigh;
        var half = TripletsPerWindow * step;
        var input = 0;
        var output = 0;

        // Six remaining RGB pixels make both 16-byte loads and the overlapping store safe.
        for (; output <= destination.Length - Vector128<byte>.Count; output += OutputBytes)
        {
            ref var start = ref MemoryMarshal.GetReference(source);
            var low = Vector128.LoadUnsafe(ref start, (nuint)input);
            var high = Vector128.LoadUnsafe(ref start, (nuint)(input + half));
            var packed = Vector128.Shuffle(low, lowMask) | Vector128.Shuffle(high, highMask);
            packed.StoreUnsafe(ref MemoryMarshal.GetReference(destination), (nuint)output);
            input += BatchPixels * step;
        }

        return output;
    }

    /// <summary>Gathers one-, two-, four-, or eight-byte pixels from a sparse row.</summary>
    /// <typeparam name="T">The type holding one pixel.</typeparam>
    /// <param name="source">The input beginning at the first selected pixel.</param>
    /// <param name="destination">The exact output area.</param>
    /// <param name="stride">The distance between input pixels.</param>
    private static void CopyLanes<T>(ReadOnlySpan<T> source, Span<T> destination, int stride)
        where T : unmanaged
    {
        var copied = 0;
        if (stride == EvenStride && Vector128.IsHardwareAccelerated)
        {
            copied = CopyEvenVectors(source, destination);
        }

        for (var index = copied; index < destination.Length; index++)
        {
            destination[index] = source[index * stride];
        }
    }

    /// <summary>Compacts full pairs of vectors without loading past the end of a row.</summary>
    /// <typeparam name="T">The type holding one pixel.</typeparam>
    /// <param name="source">The available pixels, starting at the first selected pixel.</param>
    /// <param name="destination">The packed output pixels.</param>
    /// <returns>The number of pixels written.</returns>
    private static int CopyEvenVectors<T>(ReadOnlySpan<T> source, Span<T> destination)
        where T : unmanaged
    {
        var lanes = Vector128<T>.Count;
        var limit = Math.Min(source.Length / EvenStride, destination.Length) - lanes;
        var index = 0;
        for (; index <= limit; index += lanes)
        {
            var offset = (nuint)(index * EvenStride);
            var left = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), offset);
            var right = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), offset + (nuint)lanes);
            VectorUnzip.EvenLanes(left, right).StoreUnsafe(ref MemoryMarshal.GetReference(destination), (nuint)index);
        }

        return index;
    }
}
