// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Video.Avi;

/// <summary>Writes an uncompressed AVI video frame from packed RGBA8.</summary>
internal static class AviRaster
{
    /// <summary>The largest output span requested when writing pixel data.</summary>
    private const int BytesPerBlock = 16_384;

    /// <summary>The byte offset of blue in RGBA and red in BGRX.</summary>
    private const int RedBlueOffset = ImageSize.PixelBytes - sizeof(ushort);

    /// <summary>The byte offset of the unused fourth channel in BGRX.</summary>
    private const int UnusedOffset = ImageSize.PixelBytes - 1;

    /// <summary>Swaps red and blue and clears the unused byte in four packed pixels.</summary>
    private static readonly Vector128<byte> BlueGreenRedUnusedOrder =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0xFF, 0x06, 0x05, 0x04, 0xFF, 0x0A, 0x09, 0x08, 0xFF, 0x0E, 0x0D, 0x0C, 0xFF);

    /// <summary>Appends a stream-zero uncompressed frame, including its chunk header.</summary>
    /// <param name="frame">The validated top-down RGBA8 pixels.</param>
    /// <param name="layout">The validated file layout.</param>
    /// <param name="destination">The output writer at the frame boundary.</param>
    /// <param name="cancellationToken">Cancels frame output between blocks.</param>
    internal static void WriteFrame(ReadOnlySpan<byte> frame, in AviLayout layout, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        // Microsoft AVI RIFF File Reference, Stream Data: 00db is uncompressed video in stream zero.
        cancellationToken.ThrowIfCancellationRequested();
        AviHeaders.WriteChunkHeader(destination.GetSpan(AviHeaders.ChunkHeaderLength), "00db"u8, layout.FrameBytes);
        destination.Advance(AviHeaders.ChunkHeaderLength);

        var rowBytes = layout.RowBytes;
        for (var offset = frame.Length; offset != 0; offset -= rowBytes)
        {
            WriteRow(frame.Slice(offset - rowBytes, rowBytes), destination, cancellationToken);
        }
    }

    /// <summary>Converts exact RGBA8 samples to BGRX without compositing.</summary>
    /// <param name="source">The packed RGBA8 samples.</param>
    /// <param name="destination">The exact-length packed BGRX output.</param>
    /// <param name="vectorize">Whether byte-level SIMD is available.</param>
    internal static void CopyBlueGreenRedUnused(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        // Microsoft Uncompressed RGB Video Subtypes, RGB32: the fourth byte is unused.
        var offset = vectorize ? CopyVectors(source, destination) : 0;
        for (; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            destination[offset] = source[offset + RedBlueOffset];
            destination[offset + 1] = source[offset + 1];
            destination[offset + RedBlueOffset] = source[offset];
            destination[offset + UnusedOffset] = 0;
        }
    }

    /// <summary>Writes a scanline without requesting unbounded writer space.</summary>
    /// <param name="source">The top-down raster's input scanline.</param>
    /// <param name="destination">The output writer at the scanline boundary.</param>
    /// <param name="cancellationToken">Cancels output between blocks.</param>
    private static void WriteRow(ReadOnlySpan<byte> source, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = Math.Min(source.Length, BytesPerBlock);
            CopyBlueGreenRedUnused(source[..bytes], destination.GetSpan(bytes)[..bytes], Vector128.IsHardwareAccelerated);
            destination.Advance(bytes);
            source = source[bytes..];
        }
    }

    /// <summary>Converts the complete vectors of an RGBA8 span to BGRX.</summary>
    /// <param name="source">The packed RGBA8 samples.</param>
    /// <param name="destination">The exact-length packed BGRX output.</param>
    /// <returns>The byte index of the remaining scalar pixels.</returns>
    private static int CopyVectors(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(destination);
        var offset = 0;
        for (; offset <= source.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
        {
            var pixels = Vector128.LoadUnsafe(ref from, (nuint)offset);
            Vector128.Shuffle(pixels, BlueGreenRedUnusedOrder).StoreUnsafe(ref to, (nuint)offset);
        }

        return offset;
    }
}
