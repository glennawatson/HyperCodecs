// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes a top-down V4 bitmap with explicit straight-alpha bitfields.</summary>
internal static class BmpEncoder
{
    /// <summary>The number of bytes preceding the first pixel.</summary>
    internal const int HeaderLength = BmpFileHeader.Length + DibLength;

    /// <summary>The length of BITMAPV4HEADER.</summary>
    private const int DibLength = 108;

    /// <summary>The largest pixel span requested from the caller's writer.</summary>
    private const int MaximumChunkBytes = 16_384;

    /// <summary>The offset of bfOffBits within BITMAPFILEHEADER.</summary>
    private const int FileOffsetField = 10;

    /// <summary>The offset of bV4Height within BITMAPV4HEADER.</summary>
    private const int HeightField = 8;

    /// <summary>The offset of bV4Planes within BITMAPV4HEADER.</summary>
    private const int PlanesField = 12;

    /// <summary>The offset of bV4BitCount within BITMAPV4HEADER.</summary>
    private const int DepthField = 14;

    /// <summary>The offset of bV4V4Compression within BITMAPV4HEADER.</summary>
    private const int CompressionField = 16;

    /// <summary>The offset of bV4SizeImage within BITMAPV4HEADER.</summary>
    private const int ImageLengthField = 20;

    /// <summary>The offset of bV4RedMask within BITMAPV4HEADER.</summary>
    private const int RedMaskField = 40;

    /// <summary>The offset of bV4GreenMask within BITMAPV4HEADER.</summary>
    private const int GreenMaskField = 44;

    /// <summary>The offset of bV4BlueMask within BITMAPV4HEADER.</summary>
    private const int BlueMaskField = 48;

    /// <summary>The offset of bV4AlphaMask within BITMAPV4HEADER.</summary>
    private const int AlphaMaskField = 52;

    /// <summary>The offset of bV4CSType within BITMAPV4HEADER.</summary>
    private const int ColourSpaceField = 56;

    /// <summary>The red bits of a little-endian BGRA pixel.</summary>
    private const uint RedMask = 0x00FF0000;

    /// <summary>The green bits of a little-endian BGRA pixel.</summary>
    private const uint GreenMask = 0x0000FF00;

    /// <summary>The blue bits of a little-endian BGRA pixel.</summary>
    private const uint BlueMask = 0x000000FF;

    /// <summary>The alpha bits of a little-endian BGRA pixel.</summary>
    private const uint AlphaMask = 0xFF000000;

    /// <summary>The Windows LCS_sRGB colour space identifier.</summary>
    private const uint Srgb = 0x73524742;

    /// <summary>The shift between red and blue in a packed pixel.</summary>
    private const int SwapShift = 16;

    /// <summary>The byte offset of blue in the source RGBA pixel.</summary>
    private const int BlueByte = 2;

    /// <summary>The byte offset of alpha in either pixel order.</summary>
    private const int AlphaByte = 3;

    /// <summary>Appends a BMP file without changing the input pixels or premultiplying alpha.</summary>
    /// <param name="pixels">The packed top-down RGBA8 pixels validated by the dispatcher.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer that receives the BMP file.</param>
    /// <param name="cancellationToken">Cancels header and pixel output.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var imageLength = size.RedGreenBlueAlphaByteCount;
        WriteHeader(destination, size, imageLength);
        var rowBytes = size.Width * ImageSize.PixelBytes;
        for (var offset = 0; offset < imageLength; offset += rowBytes)
        {
            WriteRow(pixels.Slice(offset, rowBytes), destination, cancellationToken);
        }
    }

    /// <summary>Writes BITMAPFILEHEADER and the following BITMAPV4HEADER.</summary>
    /// <param name="destination">The writer positioned at the start of the file.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="imageLength">The total length of the stored rows.</param>
    private static void WriteHeader(IBufferWriter<byte> destination, ImageSize size, int imageLength)
    {
        var header = destination.GetSpan(HeaderLength)[..HeaderLength];
        header.Clear();

        // BITMAPFILEHEADER, Members: bfOffBits is relative to the start of the file.
        "BM"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[sizeof(ushort)..], (uint)imageLength + HeaderLength);
        BinaryPrimitives.WriteUInt32LittleEndian(header[FileOffsetField..], HeaderLength);
        WriteDib(header[BmpFileHeader.Length..], size, imageLength);
        destination.Advance(HeaderLength);
    }

    /// <summary>Describes double word-aligned, byte-wide colour channels with explicit alpha.</summary>
    /// <param name="header">The cleared V4 information header.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="imageLength">The total length of the stored rows.</param>
    private static void WriteDib(Span<byte> header, ImageSize size, int imageLength)
    {
        // BITMAPV4HEADER, Members: negative bV4Height stores rows top-down with BI_BITFIELDS.
        BinaryPrimitives.WriteUInt32LittleEndian(header, DibLength);
        BinaryPrimitives.WriteInt32LittleEndian(header[sizeof(uint)..], size.Width);
        BinaryPrimitives.WriteInt32LittleEndian(header[HeightField..], -size.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(header[PlanesField..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header[DepthField..], BmpHeader.DoubleWordDepth);
        BinaryPrimitives.WriteUInt32LittleEndian(header[CompressionField..], (uint)BmpCompression.BitFields);
        BinaryPrimitives.WriteInt32LittleEndian(header[ImageLengthField..], imageLength);
        BinaryPrimitives.WriteUInt32LittleEndian(header[RedMaskField..], RedMask);
        BinaryPrimitives.WriteUInt32LittleEndian(header[GreenMaskField..], GreenMask);
        BinaryPrimitives.WriteUInt32LittleEndian(header[BlueMaskField..], BlueMask);
        BinaryPrimitives.WriteUInt32LittleEndian(header[AlphaMaskField..], AlphaMask);
        BinaryPrimitives.WriteUInt32LittleEndian(header[ColourSpaceField..], Srgb);
    }

    /// <summary>Writes one scanline in bounded blocks without requesting a contiguous whole image.</summary>
    /// <param name="source">The packed source row, without padding.</param>
    /// <param name="destination">The file writer at the first pixel of the row.</param>
    /// <param name="cancellationToken">Cancels conversion and output between blocks.</param>
    private static void WriteRow(ReadOnlySpan<byte> source, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, MaximumChunkBytes);
            ConvertPixels(source[..length], destination.GetSpan(length), Vector128.IsHardwareAccelerated);
            destination.Advance(length);
            source = source[length..];
        }
    }

    /// <summary>Swaps red and blue without modifying green or alpha.</summary>
    /// <param name="source">The packed RGBA source pixels.</param>
    /// <param name="destination">The storage for the same pixels in BGRA order.</param>
    /// <param name="vectorize">Whether hardware SIMD on little-endian packed pixels is enabled.</param>
    private static void ConvertPixels(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        if (vectorize)
        {
            var keep = Vector128.Create(GreenMask | AlphaMask);
            var red = Vector128.Create(RedMask);
            var blue = Vector128.Create(BlueMask);
            while (source.Length >= Vector128<byte>.Count)
            {
                var pixels = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source)).AsUInt32();
                var unchanged = pixels & keep;
                var swapped = ((pixels & blue) << SwapShift) | ((pixels & red) >>> SwapShift);
                (unchanged | swapped).AsByte().StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[Vector128<byte>.Count..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            destination[offset] = source[offset + BlueByte];
            destination[offset + 1] = source[offset + 1];
            destination[offset + BlueByte] = source[offset];
            destination[offset + AlphaByte] = source[offset + AlphaByte];
        }
    }
}
