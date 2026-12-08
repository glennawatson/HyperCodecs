// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.SunRaster;

/// <summary>Writes 24-bit RT_STANDARD Sun rasterfiles without a colour map.</summary>
internal static class SunRasterEncoder
{
    /// <summary>The byte offset of blue in RGBA and red in BGR.</summary>
    private const int RedBlueOffset = SunRasterHeader.ColorPlanes - 1;

    /// <summary>The number of BGR bytes produced by one vector.</summary>
    private const int VectorBlueGreenRedBytes = 4 * SunRasterHeader.ColorPlanes;

    /// <summary>Compacts four RGBA pixels to BGR triples.</summary>
    private static readonly Vector128<byte> BlueGreenRedIndices =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0x06, 0x05, 0x04, 0x0A, 0x09, 0x08, 0x0E, 0x0D, 0x0C, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>Writes uncompressed top-down BGR, dropping alpha without compositing.</summary>
    /// <param name="pixels">The exact packed, top-down RGBA8 source.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer to receive the rasterfile.</param>
    /// <param name="cancellationToken">Cancels before the header and between scanlines.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rowBytes = SunRasterHeader.GetRowBytes(size.Width, SunRasterHeader.TrueColorDepth);
        SunRasterHeader.WriteStandard(destination.GetSpan(SunRasterHeader.HeaderBytes), size, rowBytes * size.Height, cancellationToken);
        destination.Advance(SunRasterHeader.HeaderBytes);

        var redGreenBlueAlphaBytes = size.Width * ImageSize.PixelBytes;
        var blueGreenRedBytes = size.Width * SunRasterHeader.ColorPlanes;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = destination.GetSpan(rowBytes)[..rowBytes];
            PackBlueGreenRed(pixels[..redGreenBlueAlphaBytes], row[..blueGreenRedBytes], Vector128.IsHardwareAccelerated);
            row[blueGreenRedBytes..].Clear();
            destination.Advance(rowBytes);
            pixels = pixels[redGreenBlueAlphaBytes..];
        }
    }

    /// <summary>Copies the source colour channels into an exact BGR scanline.</summary>
    /// <param name="source">The RGBA8 pixels, excluding row padding.</param>
    /// <param name="destination">The BGR bytes, excluding row padding.</param>
    /// <param name="vectorize">Whether to use SIMD before the scalar tail.</param>
    internal static void PackBlueGreenRed(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        if (vectorize)
        {
            // The last four lanes of each store are overwritten by the next batch or scalar tail.
            while (destination.Length >= Vector128<byte>.Count)
            {
                var pixels = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                Vector128.Shuffle(pixels, BlueGreenRedIndices).StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[Vector128<byte>.Count..];
                destination = destination[VectorBlueGreenRedBytes..];
            }
        }

        while (!destination.IsEmpty)
        {
            destination[0] = source[RedBlueOffset];
            destination[1] = source[1];
            destination[RedBlueOffset] = source[0];
            source = source[ImageSize.PixelBytes..];
            destination = destination[SunRasterHeader.ColorPlanes..];
        }
    }
}
