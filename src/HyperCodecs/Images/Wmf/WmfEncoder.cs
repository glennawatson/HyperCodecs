// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Images.Wmf;

/// <summary>Writes a placeable WMF with one top-down, uncompressed 32-bit device independent bitmap.</summary>
internal static class WmfEncoder
{
    /// <summary>The container and record overhead in bytes, excluding pixels.</summary>
    internal const int FileOverhead = PrefixBytes + WmfRecords.RecordHeaderBytes;

    /// <summary>The number of bytes in a mapping-mode record.</summary>
    private const int MapModeBytes = WmfRecords.RecordHeaderBytes + sizeof(ushort);

    /// <summary>The number of bytes in a window-extents record.</summary>
    private const int WindowExtentBytes = WmfRecords.RecordHeaderBytes + WmfParameters.PointBytes;

    /// <summary>The bitmap transfer record's offset from the file start.</summary>
    private const int TransferOffset = WmfHeader.CombinedBytes + MapModeBytes + WindowExtentBytes;

    /// <summary>The number of bytes before the embedded pixel payload.</summary>
    private const int PrefixBytes = TransferOffset + WmfStretchDeviceIndependentBitmap.HeaderBytes;

    /// <summary>The full META_SETMAPMODE function word.</summary>
    private const ushort MapModeFunction = 0x0103;

    /// <summary>The mode that lets the playback viewport scale both axes.</summary>
    private const ushort AnisotropicMode = 8;

    /// <summary>The full META_SETWINDOWEXT function word.</summary>
    private const ushort WindowExtentFunction = 0x020C;

    /// <summary>The maximum contiguous pixel span requested from the output writer.</summary>
    private const int OutputBlockBytes = 16_384;

    /// <summary>The blue offset in an RGBA sample and red offset in a BGRX sample.</summary>
    private const int RedBlueOffset = 2;

    /// <summary>The ignored high byte in the stored sample.</summary>
    private const int ReservedOffset = 3;

    /// <summary>Clears the unused fourth byte in each stored sample.</summary>
    private static readonly Vector128<byte> BlueGreenRedUnusedMask =
        Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0x00);

    /// <summary>Appends a 96-dpi metafile with an embedded RGB raster; source alpha is not stored.</summary>
    /// <param name="pixels">Exact packed top-down RGBA8 input.</param>
    /// <param name="size">The raster dimensions, each at most 32767.</param>
    /// <param name="destination">The receiver of the complete placeable metafile.</param>
    /// <param name="cancellationToken">Cancels before writing and between output blocks.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dimension or encoded length exceeds its limit, or the input length does not match the dimensions.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, (int)short.MaxValue);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, (int)short.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixels.Length, int.MaxValue - FileOverhead, nameof(pixels));

        WritePrefix(destination, size, pixels.Length);
        WritePixels(pixels, destination, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        WmfRecords.WritePrefix(destination.GetSpan(WmfRecords.RecordHeaderBytes), WmfRecords.RecordHeaderWords, (ushort)WmfRecordType.End);
        destination.Advance(WmfRecords.RecordHeaderBytes);
    }

    /// <summary>Writes file sizes and header fields without seeking or backpatching.</summary>
    /// <param name="destination">The output positioned at the start of the file.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="pixelBytes">The length of the embedded pixel array.</param>
    private static void WritePrefix(IBufferWriter<byte> destination, ImageSize size, int pixelBytes)
    {
        var prefix = destination.GetSpan(PrefixBytes)[..PrefixBytes];
        var transferWords = (uint)((WmfStretchDeviceIndependentBitmap.HeaderBytes + pixelBytes) / sizeof(ushort));
        WmfHeader.Write(prefix, size, FileOverhead - WmfHeader.CombinedBytes + pixelBytes, transferWords);
        WriteMapping(prefix[WmfHeader.CombinedBytes..], size);
        WmfStretchDeviceIndependentBitmap.WriteHeader(prefix[TransferOffset..], size, transferWords);
        destination.Advance(PrefixBytes);
    }

    /// <summary>Defines a logical window the same size as the embedded bitmap.</summary>
    /// <param name="destination">The two leading mapping records.</param>
    /// <param name="size">The size of the initial logical window.</param>
    private static void WriteMapping(Span<byte> destination, ImageSize size)
    {
        WmfRecords.WritePrefix(destination, MapModeBytes / sizeof(ushort), MapModeFunction);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[WmfRecords.RecordHeaderBytes..], AnisotropicMode);

        var extents = destination[MapModeBytes..];
        WmfRecords.WritePrefix(extents, WindowExtentBytes / sizeof(ushort), WindowExtentFunction);
        WmfParameters.WriteExtent(extents[WmfRecords.RecordHeaderBytes..], size);
    }

    /// <summary>Writes top-down pixels in bounded blocks, retaining RGB even when source alpha is zero.</summary>
    /// <param name="pixels">The packed source raster.</param>
    /// <param name="destination">The output writer at the start of the device independent bitmap pixels.</param>
    /// <param name="cancellationToken">Cancels conversion and output between blocks.</param>
    private static void WritePixels(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var vectorize = BmpBlueGreenRedRows.IsShuffleAccelerated;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, OutputBlockBytes);
            WriteBlueGreenRedUnused(pixels[..length], destination.GetSpan(length), vectorize);
            destination.Advance(length);
            pixels = pixels[length..];
        }
    }

    /// <summary>Swaps red and blue bytes and writes zero to each reserved byte.</summary>
    /// <param name="source">A complete block of packed RGBA8 samples.</param>
    /// <param name="destination">The BGRX output block.</param>
    /// <param name="vectorize">Whether the runtime provides hardware byte shuffles.</param>
    private static void WriteBlueGreenRedUnused(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        if (vectorize)
        {
            while (source.Length >= Vector128<byte>.Count)
            {
                var redGreenBlueAlpha = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                var blueGreenRedUnused = Vector128.Shuffle(redGreenBlueAlpha, PackedRedGreenBlueAlphaSamples.RedBlueSwap) & BlueGreenRedUnusedMask;
                blueGreenRedUnused.StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[Vector128<byte>.Count..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            destination[offset] = source[offset + RedBlueOffset];
            destination[offset + 1] = source[offset + 1];
            destination[offset + RedBlueOffset] = source[offset];
            destination[offset + ReservedOffset] = 0;
        }
    }
}
