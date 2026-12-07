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
    private const int WideRgbBytes = PackedRgbSamples.PixelBytes * sizeof(ushort);

    /// <summary>The first two selected triplets from an RGB24 window.</summary>
    private static readonly Vector128<byte> RgbTripletsLow =
        Vector128.Create((byte)0x00, 0x01, 0x02, 0x06, 0x07, 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>The last two selected triplets from an RGB24 window.</summary>
    private static readonly Vector128<byte> RgbTripletsHigh =
        Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x06, 0x07, 0x08, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>The first two selected triplets from a BGRX8 window, reordered into RGB.</summary>
    private static readonly Vector128<byte> BgrxTripletsLow =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0x0A, 0x09, 0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>The last two selected triplets from a BGRX8 window, reordered into RGB.</summary>
    private static readonly Vector128<byte> BgrxTripletsHigh =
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
            case PngInputLayout.Bgrx8:
            {
                CopyBgrx(source, destination, stride);
                break;
            }

            case PngInputLayout.PremultipliedBgra8:
            {
                CopyBgra(source, destination, stride);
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

        if (BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, ushort>(source[..destination.Length]), MemoryMarshal.Cast<byte, ushort>(destination));
        }
        else if (stride == 1)
        {
            source[..destination.Length].CopyTo(destination);
        }
    }

    /// <summary>Gathers complete pixels without changing their layout.</summary>
    /// <param name="source">The input beginning at the first selected pixel.</param>
    /// <param name="destination">The exact output area.</param>
    /// <param name="stride">The distance between input pixels.</param>
    /// <param name="pixelBytes">The pixel size in bytes.</param>
    private static void Gather(ReadOnlySpan<byte> source, Span<byte> destination, int stride, int pixelBytes)
    {
        switch (pixelBytes)
        {
            case sizeof(byte):
            {
                CopyLanes(source, destination, stride);
                break;
            }

            case sizeof(ushort):
            {
                CopyLanes(MemoryMarshal.Cast<byte, ushort>(source), MemoryMarshal.Cast<byte, ushort>(destination), stride);
                break;
            }

            case sizeof(uint):
            {
                CopyLanes(MemoryMarshal.Cast<byte, uint>(source), MemoryMarshal.Cast<byte, uint>(destination), stride);
                break;
            }

            case sizeof(ulong):
            {
                CopyLanes(MemoryMarshal.Cast<byte, ulong>(source), MemoryMarshal.Cast<byte, ulong>(destination), stride);
                break;
            }

            case WideRgbBytes:
            {
                var step = stride * WideRgbBytes;
                var input = 0;
                for (var output = 0; output < destination.Length; output += WideRgbBytes)
                {
                    source.Slice(input, WideRgbBytes).CopyTo(destination[output..]);
                    input += step;
                }

                break;
            }

            default:
            {
                CopyTriplets(source, destination, stride, PackedRgbSamples.PixelBytes, bgrx: false);
                break;
            }
        }
    }

    /// <summary>Converts to straight alpha as required by PNG (2003) §6.2.</summary>
    /// <param name="source">The first selected pixel through the end of the scanline.</param>
    /// <param name="destination">The exact output area for the selected pixels.</param>
    /// <param name="stride">The distance between input pixels.</param>
    private static void CopyBgra(ReadOnlySpan<byte> source, Span<byte> destination, int stride)
    {
        if (stride != 1)
        {
            CopyLanes(MemoryMarshal.Cast<byte, uint>(source), MemoryMarshal.Cast<byte, uint>(destination), stride);
            source = destination;
        }

        PremultipliedBgra.ConvertRow(source[..destination.Length], destination, Vector128.IsHardwareAccelerated);
    }

    /// <summary>Writes RGB channels from opaque BGR pixels with an unused fourth byte.</summary>
    /// <param name="source">The first selected pixel through the end of the scanline.</param>
    /// <param name="destination">The exact output area for the selected pixels.</param>
    /// <param name="stride">The distance between input pixels.</param>
    private static void CopyBgrx(ReadOnlySpan<byte> source, Span<byte> destination, int stride)
    {
        if (stride == 1)
        {
            var sourceBytes = (destination.Length / PackedRgbSamples.PixelBytes) * ImageSize.PixelBytes;
            PackedRgbSamples.Copy(source[..sourceBytes], destination, bgr: true, Vector128.IsHardwareAccelerated);
            return;
        }

        CopyTriplets(source, destination, stride, ImageSize.PixelBytes, bgrx: true);
    }

    /// <summary>Gathers three colour bytes from each selected pixel.</summary>
    /// <param name="source">The input beginning at the first selected pixel.</param>
    /// <param name="destination">The exact packed RGB output area.</param>
    /// <param name="stride">The distance between input pixels.</param>
    /// <param name="pixelBytes">The input pixel size in bytes.</param>
    /// <param name="bgrx">Whether the input colour order is reversed.</param>
    private static void CopyTriplets(ReadOnlySpan<byte> source, Span<byte> destination, int stride, int pixelBytes, bool bgrx)
    {
        const int Blue = PackedRgbSamples.PixelBytes - 1;
        var redOffset = bgrx ? Blue : 0;
        var blueOffset = Blue - redOffset;
        var step = stride * pixelBytes;
        if (stride == EvenStride && Vector128.IsHardwareAccelerated)
        {
            var copied = CopyEvenTriplets(source, destination, step, bgrx);
            source = source[((copied / PackedRgbSamples.PixelBytes) * step)..];
            destination = destination[copied..];
        }

        var input = 0;
        for (var output = 0; output < destination.Length; output += PackedRgbSamples.PixelBytes)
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
    /// <param name="bgrx">Whether the source uses blue-first four-byte pixels.</param>
    /// <returns>The number of complete RGB bytes copied.</returns>
    private static int CopyEvenTriplets(ReadOnlySpan<byte> source, Span<byte> destination, int step, bool bgrx)
    {
        const int BatchPixels = TripletsPerWindow + TripletsPerWindow;
        const int OutputBytes = BatchPixels * PackedRgbSamples.PixelBytes;
        var lowMask = bgrx ? BgrxTripletsLow : RgbTripletsLow;
        var highMask = bgrx ? BgrxTripletsHigh : RgbTripletsHigh;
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
