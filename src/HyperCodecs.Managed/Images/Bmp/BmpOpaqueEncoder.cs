// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes uncompressed Windows bitmaps without an alpha channel.</summary>
internal static class BmpOpaqueEncoder
{
    /// <summary>The maximum number of pixels converted between cancellation checks.</summary>
    private const int ChunkPixels = 4_096;

    /// <summary>The shift of red in a 5:5:5 word.</summary>
    private const int Red555Shift = 10;

    /// <summary>The shift of red in a 5:6:5 word.</summary>
    private const int Red565Shift = 11;

    /// <summary>The shift of green in either 16-bit pixel.</summary>
    private const int GreenShift = 5;

    /// <summary>The bits dropped when reducing a sample to five bits.</summary>
    private const int FiveBitDrop = 3;

    /// <summary>The bits dropped when reducing a sample to six bits.</summary>
    private const int SixBitDrop = 2;

    /// <summary>Writes a bottom-up BMP from packed RGB8 pixels.</summary>
    /// <param name="pixels">The packed top-down RGB8 pixels.</param>
    /// <param name="header">The uncompressed bitmap layout.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels validation and output.</param>
    internal static void EncodeRgb(ReadOnlySpan<byte> pixels, BmpHeader header, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        var count = header.Size.RedGreenBlueAlphaByteCount / PixelSizes.RgbaBytes;
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, count * BmpBlueGreenRedRows.BlueGreenRedBytes);
        Encode(pixels, header, BmpBlueGreenRedRows.BlueGreenRedBytes, destination, cancellationToken);
    }

    /// <summary>Writes a bottom-up BMP from validated packed RGB8 or RGBA8 pixels.</summary>
    /// <param name="pixels">The packed top-down RGB8 or RGBA8 pixels.</param>
    /// <param name="header">The uncompressed bitmap layout.</param>
    /// <param name="sourcePixelBytes">The number of source bytes per pixel.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels output between blocks.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, BmpHeader header, int sourcePixelBytes, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var outputPixelBytes = header.BitsPerPixel / BmpHeader.IndexDepth;
        var rowBytes = header.Size.Width * outputPixelBytes;
        var stride = BmpOutputRows.Align(rowBytes);
        var padding = stride - rowBytes;
        var sourceRowBytes = header.Size.Width * sourcePixelBytes;
        var rgb565 = header.Compression == BmpCompression.BitFields;
        ReadOnlySpan<uint> masks = rgb565 ? [0xF800U, 0x07E0U, 0x001FU] : [];
        BmpOutputHeader.Write(destination, header, (uint)stride * (uint)header.Size.Height, [], masks);
        for (var offset = pixels.Length - sourceRowBytes; offset >= 0; offset -= sourceRowBytes)
        {
            WriteRow(pixels.Slice(offset, sourceRowBytes), destination, sourcePixelBytes, outputPixelBytes, rgb565, cancellationToken);
            BmpOutputRows.WritePadding(destination, padding);
        }
    }

    /// <summary>Converts and writes one scanline without its padding.</summary>
    /// <param name="source">One source scanline.</param>
    /// <param name="destination">The file writer.</param>
    /// <param name="sourcePixelBytes">The number of source bytes per pixel.</param>
    /// <param name="outputPixelBytes">The number of output bytes per pixel.</param>
    /// <param name="rgb565">Whether word pixels use six bits of green.</param>
    /// <param name="cancellationToken">Cancels between blocks.</param>
    private static void WriteRow(ReadOnlySpan<byte> source, IBufferWriter<byte> destination, int sourcePixelBytes, int outputPixelBytes, bool rgb565, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(source.Length / sourcePixelBytes, ChunkPixels);
            var sourceBytes = count * sourcePixelBytes;
            var written = count * outputPixelBytes;
            var block = destination.GetSpan(written)[..written];
            ConvertBlock(source[..sourceBytes], block, sourcePixelBytes, outputPixelBytes, rgb565);

            destination.Advance(written);
            source = source[sourceBytes..];
        }
    }

    /// <summary>Converts one bounded block into the selected BMP layout.</summary>
    /// <param name="source">The packed source pixels.</param>
    /// <param name="destination">The stored pixel block.</param>
    /// <param name="sourcePixelBytes">The number of source bytes per pixel.</param>
    /// <param name="outputPixelBytes">The number of stored bytes per pixel.</param>
    /// <param name="rgb565">Whether word pixels use six bits of green.</param>
    private static void ConvertBlock(ReadOnlySpan<byte> source, Span<byte> destination, int sourcePixelBytes, int outputPixelBytes, bool rgb565)
    {
        if (outputPixelBytes == sizeof(ushort))
        {
            WriteWords(source, destination, rgb565);
            return;
        }

        if (sourcePixelBytes == PixelSizes.RgbaBytes && outputPixelBytes == PackedRedGreenBlueSamples.PixelBytes)
        {
            PackedRedGreenBlueSamples.Copy(source, destination, blueGreenRed: true, Vector128.IsHardwareAccelerated);
            return;
        }

        WriteBytes(source, destination, sourcePixelBytes, outputPixelBytes);
    }

    /// <summary>Stores RGB8 pixels as 5:5:5 or 5:6:5 words.</summary>
    /// <param name="source">The RGB triplets.</param>
    /// <param name="destination">The little-endian word storage.</param>
    /// <param name="rgb565">Whether to use six bits of green.</param>
    private static void WriteWords(ReadOnlySpan<byte> source, Span<byte> destination, bool rgb565)
    {
        var redShift = rgb565 ? Red565Shift : Red555Shift;
        var greenDrop = rgb565 ? SixBitDrop : FiveBitDrop;
        while (!destination.IsEmpty)
        {
            var word = ((source[0] >> FiveBitDrop) << redShift)
                | ((source[1] >> greenDrop) << GreenShift)
                | (source[BmpPalette.RedByte] >> FiveBitDrop);
            BinaryPrimitives.WriteUInt16LittleEndian(destination, (ushort)word);
            source = source[BmpBlueGreenRedRows.BlueGreenRedBytes..];
            destination = destination[sizeof(ushort)..];
        }
    }

    /// <summary>Stores BGR triples or BGRX words with the unused byte set to zero.</summary>
    /// <param name="source">The packed source pixels.</param>
    /// <param name="destination">The stored pixels.</param>
    /// <param name="sourcePixelBytes">The number of source bytes per pixel.</param>
    /// <param name="outputPixelBytes">The number of output bytes per pixel.</param>
    private static void WriteBytes(ReadOnlySpan<byte> source, Span<byte> destination, int sourcePixelBytes, int outputPixelBytes)
    {
        while (!destination.IsEmpty)
        {
            destination[0] = source[BmpPalette.RedByte];
            destination[1] = source[1];
            destination[BmpPalette.RedByte] = source[0];
            if (outputPixelBytes == sizeof(uint))
            {
                destination[BmpBlueGreenRedRows.BlueGreenRedBytes] = 0;
            }

            source = source[sourcePixelBytes..];
            destination = destination[outputPixelBytes..];
        }
    }
}
