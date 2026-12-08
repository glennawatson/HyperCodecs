// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Emf;

/// <summary>Encodes an original enhanced metafile containing a single opaque raster.</summary>
internal static class EmfEncoder
{
    /// <summary>The size of the fixed EMR_STRETCHDIBITS fields.</summary>
    private const int StretchRecordByteCount = 80;

    /// <summary>The size of the uncompressed device independent bitmap's BITMAPINFOHEADER.</summary>
    private const int BitmapHeaderByteCount = 40;

    /// <summary>The offset of the raster pixels from the start of the stretch record.</summary>
    private const int PixelOffset = StretchRecordByteCount + BitmapHeaderByteCount;

    /// <summary>The total bytes of control and bitmap headers, excluding pixel data.</summary>
    private const int Overhead = EmfContainerWriter.EnvelopeByteCount + PixelOffset;

    /// <summary>The two control records and the intervening drawing record.</summary>
    private const uint RecordCount = 3;

    /// <summary>The device independent bitmap header stores one plane and 32 bits per pixel in adjacent words.</summary>
    private const uint OnePlaneBlueGreenRedUnused32 = 0x00200001;

    /// <summary>The raster operation that copies the source bitmap without blending.</summary>
    private const uint SourceCopy = 0x00CC0020;

    /// <summary>The number of pixels per metre at 100 dots per inch, rounded to the nearest integer.</summary>
    private const uint ReferencePixelsPerMetre = 3_937;

    /// <summary>The maximum number of image bytes processed between cancellation checks.</summary>
    private const int BlockByteCount = 16_384;

    /// <summary>The blue component's byte offset in RGBA8 and the red component's offset in BGRX32.</summary>
    private const int RedBlueOffset = 2;

    /// <summary>The unused byte offset in BGRX32.</summary>
    private const int ReservedOffset = 3;

    /// <summary>Keeps the colour bytes and zeroes the spare byte in each four-byte pixel.</summary>
    private static readonly Vector128<byte> RedGreenBlueMask = Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0, 0xFF, 0xFF, 0xFF, 0, 0xFF, 0xFF, 0xFF, 0, 0xFF, 0xFF, 0xFF, 0);

    /// <summary>Appends an EMF containing top-down uncompressed BGRX32. Input alpha is ignored without changing RGB.</summary>
    /// <param name="pixels">The exact top-down RGBA8 raster with straight alpha.</param>
    /// <param name="size">The raster dimensions at a nominal 100 dots per inch.</param>
    /// <param name="destination">The receiver of the encoded file.</param>
    /// <param name="cancellationToken">Cancels encoding. The writer may contain partial output.</param>
    /// <exception cref="ArgumentNullException">The writer is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The raster or dimensions are outside the supported range.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ValidateRaster(size, pixels);
        EmfContainerWriter.WriteHeader(size, (uint)pixels.Length + Overhead, RecordCount, destination);
        WriteBitmapHeader(size, (uint)pixels.Length, destination);
        WritePixels(pixels, destination, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        EmfContainerWriter.WriteEnd(destination);
    }

    /// <summary>Requires dimensions and byte counts that fit both the EMF fields and an input span.</summary>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="pixels">The supplied source raster.</param>
    private static void ValidateRaster(ImageSize size, ReadOnlySpan<byte> pixels)
    {
        const int MaximumPixelBytes = int.MaxValue - Overhead;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, EmfContainerWriter.MaximumFrameDimension);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, EmfContainerWriter.MaximumFrameDimension);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixels.Length, MaximumPixelBytes, nameof(pixels));
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)pixels.Length, (long)size.Width * size.Height * ImageSize.PixelBytes, nameof(pixels));
    }

    /// <summary>Writes the source-copy record and its uncompressed bitmap information header.</summary>
    /// <param name="size">The identical source and destination dimensions.</param>
    /// <param name="pixelBytes">The uncompressed BGRX payload length.</param>
    /// <param name="destination">The receiver of the record prefix.</param>
    private static void WriteBitmapHeader(ImageSize size, uint pixelBytes, IBufferWriter<byte> destination)
    {
        var width = (uint)size.Width;
        var height = (uint)size.Height;
        ReadOnlySpan<uint> fields =
        [
            (uint)EmfCommand.StretchDeviceIndependentBitmapBits, PixelOffset + pixelBytes,
            0, 0, width - 1, height - 1, // Inclusive drawing bounds.
            0, 0, 0, 0, width, height, // Destination origin, source origin and source dimensions.
            StretchRecordByteCount, BitmapHeaderByteCount, PixelOffset, pixelBytes,
            0, SourceCopy, width, height, // DIB_RGB_COLORS, SRCCOPY and destination dimensions.
            BitmapHeaderByteCount, width, unchecked((uint)-size.Height), OnePlaneBlueGreenRedUnused32,
            0, pixelBytes, ReferencePixelsPerMetre, ReferencePixelsPerMetre, 0, 0, // BI_RGB; no color table.
        ];
        EmfContainerWriter.WriteWords(fields, destination);
    }

    /// <summary>Streams complete BGRX pixels without allocating a staging buffer.</summary>
    /// <param name="pixels">The packed source RGBA8 bytes.</param>
    /// <param name="destination">The receiver of the bitmap bits.</param>
    /// <param name="cancellationToken">Cancels between blocks of pixels.</param>
    private static void WritePixels(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        // A 32-bit device independent bitmap has no scanline padding, so writes can split anywhere between pixels.
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, BlockByteCount);
            SwapRedBlue(pixels[..length], destination.GetSpan(length)[..length]);
            destination.Advance(length);
            pixels = pixels[length..];
        }
    }

    /// <summary>Swaps red and blue and writes zero to each reserved byte.</summary>
    /// <param name="source">Packed RGBA8 pixels.</param>
    /// <param name="destination">The corresponding BGRX32 output.</param>
    private static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var offset = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var input = ref MemoryMarshal.GetReference(source);
            ref var output = ref MemoryMarshal.GetReference(destination);
            for (; offset <= source.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
            {
                var pixels = Vector128.LoadUnsafe(ref input, (nuint)offset);
                var swapped = Vector128.Shuffle(pixels, PackedRedGreenBlueAlphaSamples.RedBlueSwap) & RedGreenBlueMask;
                swapped.StoreUnsafe(ref output, (nuint)offset);
            }
        }

        for (; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            destination[offset] = source[offset + RedBlueOffset];
            destination[offset + 1] = source[offset + 1];
            destination[offset + RedBlueOffset] = source[offset];
            destination[offset + ReservedOffset] = 0;
        }
    }
}
