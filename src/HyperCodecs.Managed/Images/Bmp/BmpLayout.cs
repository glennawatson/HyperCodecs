// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Bmp;

/// <summary>Locates the pixel and palette bytes of a bitmap and records how to interpret them.</summary>
/// <param name="Header">The validated bitmap header.</param>
/// <param name="PixelOffset">The offset of the pixel payload from the DIB header.</param>
/// <param name="PixelLength">The size of the pixel payload.</param>
/// <param name="RowStride">The stored byte width of an uncompressed row.</param>
/// <param name="PaletteOffset">The offset of the palette from the DIB header.</param>
/// <param name="PaletteCount">The number of palette entries needed for decoding.</param>
/// <param name="Masks">The pixel channel masks.</param>
internal readonly record struct BmpLayout(
    BmpHeader Header,
    int PixelOffset,
    int PixelLength,
    int RowStride,
    int PaletteOffset,
    int PaletteCount,
    BmpMasks Masks)
{
    /// <summary>The offset of biSizeImage.</summary>
    private const int ImageLengthField = 20;

    /// <summary>The offset of biClrUsed.</summary>
    private const int ColoursUsedField = 32;

    /// <summary>The offset of bV5CSType.</summary>
    private const int ColourSpaceField = 56;

    /// <summary>The offset of bV5ProfileData.</summary>
    private const int ProfileOffsetField = 112;

    /// <summary>The offset of bV5ProfileSize.</summary>
    private const int ProfileLengthField = 116;

    /// <summary>The PROFILE_LINKED colour space type.</summary>
    private const uint LinkedProfile = 0x4C494E4B;

    /// <summary>The PROFILE_EMBEDDED colour space type.</summary>
    private const uint EmbeddedProfile = 0x4D424544;

    /// <summary>Validates the bitmap's variable-length areas before slicing them.</summary>
    /// <param name="source">The DIB including any BMP file-format gaps.</param>
    /// <param name="header">The validated header.</param>
    /// <param name="pixelOffset">The file's pixel offset relative to the DIB, or zero for a packed DIB.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The pixel storage layout.</returns>
    /// <exception cref="InvalidDataException">The bitmap palette or pixels fall outside the input.</exception>
    internal static BmpLayout Read(ReadOnlySpan<byte> source, BmpHeader header, int pixelOffset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var masks = BmpMasks.Read(source, header, out var paletteOffset);
        var tableCount = ReadPaletteCount(source, header);
        var tableEnd = paletteOffset + ((long)tableCount * header.PaletteStride);
        var start = pixelOffset == 0 ? tableEnd : pixelOffset;
        if (start < tableEnd || start >= source.Length)
        {
            throw new InvalidDataException("The BMP palette or pixel array falls outside the file.");
        }

        var end = FindPayloadEnd(source, header, (int)tableEnd, (int)start);
        var stride = RowStrideBytes(header);
        var length = ReadPayloadLength(source, header, end - (int)start, stride);
        return new(header, (int)start, length, stride, paletteOffset, BmpHeader.IsIndexed(header) ? (int)tableCount : 0, masks);
    }

    /// <summary>Bounds caller storage and rejects overlap before writing any bytes.</summary>
    /// <param name="source">The validated DIB.</param>
    /// <param name="destination">The caller's buffer.</param>
    /// <param name="length">The number of bytes to write.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The exact output span.</returns>
    /// <exception cref="InvalidOperationException">No bitmap was opened.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too small.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the source.</exception>
    internal static Span<byte> ValidateDestination(ReadOnlySpan<byte> source, Span<byte> destination, int length, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.IsEmpty)
        {
            throw new InvalidOperationException("No BMP source was opened.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        destination = destination[..length];
        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The BMP source and output must not overlap.", nameof(destination));
        }

        return destination;
    }

    /// <summary>Calculates the number of bytes in a palette table.</summary>
    /// <param name="source">The DIB beginning at its header.</param>
    /// <param name="header">The validated header.</param>
    /// <returns>The number of entries in the colour table.</returns>
    /// <exception cref="InvalidDataException">The indexed bitmap has too many palette colours.</exception>
    private static uint ReadPaletteCount(ReadOnlySpan<byte> source, BmpHeader header)
    {
        var used = header.HeaderLength == BmpHeader.CoreLength ? 0U : BinaryPrimitives.ReadUInt32LittleEndian(source[ColoursUsedField..]);
        if (!BmpHeader.IsIndexed(header))
        {
            return used;
        }

        var capacity = 1U << header.BitsPerPixel;
        if (used > capacity)
        {
            throw new InvalidDataException("The BMP palette exceeds the pixel index range.");
        }

        return used == 0 ? capacity : used;
    }

    /// <summary>Returns the row stride for double word-aligned uncompressed rows.</summary>
    /// <param name="header">The bitmap format.</param>
    /// <returns>The row stride in bytes, or zero for compressed data.</returns>
    /// <exception cref="InvalidDataException">A stored row does not fit in the input span.</exception>
    private static int RowStrideBytes(BmpHeader header)
    {
        if (header.Compression is not (BmpCompression.RedGreenBlue or BmpCompression.BitFields or BmpCompression.AlphaBitFields))
        {
            return 0;
        }

        var bits = (long)header.Size.Width * header.BitsPerPixel;
        const int DoubleWordBits = sizeof(uint) * BmpHeader.IndexDepth;
        var stride = ((bits + DoubleWordBits - 1) / DoubleWordBits) * sizeof(uint);
        return stride <= int.MaxValue ? (int)stride : throw new InvalidDataException("A BMP scanline exceeds the input span size.");
    }

    /// <summary>Separates the pixel bytes from any embedded or linked profile.</summary>
    /// <param name="source">The full DIB.</param>
    /// <param name="header">The validated header.</param>
    /// <param name="tableEnd">The first offset after the palette table.</param>
    /// <param name="pixelStart">The start of the pixel payload.</param>
    /// <returns>The exclusive upper bound of the payload.</returns>
    /// <exception cref="InvalidDataException">The profile overlaps the bitmap data or falls outside the input.</exception>
    private static int FindPayloadEnd(ReadOnlySpan<byte> source, BmpHeader header, int tableEnd, int pixelStart)
    {
        if (header.HeaderLength != BmpHeader.V5Length
            || BinaryPrimitives.ReadUInt32LittleEndian(source[ColourSpaceField..]) is not (LinkedProfile or EmbeddedProfile))
        {
            return source.Length;
        }

        // A linked profile is metadata, not a path to open while decoding an image.
        var start = BinaryPrimitives.ReadUInt32LittleEndian(source[ProfileOffsetField..]);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(source[ProfileLengthField..]);
        var end = (long)start + length;
        if (start < tableEnd || end > source.Length || length == 0 || (start <= pixelStart && end > pixelStart))
        {
            throw new InvalidDataException("The BMP colour profile overlaps the header or pixels or falls outside the file.");
        }

        return start > pixelStart ? (int)start : source.Length;
    }

    /// <summary>Determines the byte count available to the payload decoder.</summary>
    /// <param name="source">The DIB beginning at its header.</param>
    /// <param name="header">The validated header.</param>
    /// <param name="available">The bytes available between the payload start and its upper bound.</param>
    /// <param name="stride">The row stride in bytes, or zero for compressed data.</param>
    /// <returns>The number of payload bytes.</returns>
    /// <exception cref="InvalidDataException">The pixel array is truncated or has no declared length when required.</exception>
    private static int ReadPayloadLength(ReadOnlySpan<byte> source, BmpHeader header, int available, int stride)
    {
        var declared = header.HeaderLength == BmpHeader.CoreLength ? 0U : BinaryPrimitives.ReadUInt32LittleEndian(source[ImageLengthField..]);
        var rows = (long)stride * header.Size.Height;
        if (declared > available || rows > available)
        {
            throw new InvalidDataException("The BMP pixel array is truncated.");
        }

        if (stride != 0)
        {
            return (int)rows;
        }

        if (declared == 0 && header.Compression is BmpCompression.Jpeg or BmpCompression.Png)
        {
            throw new InvalidDataException("The embedded BMP image has no length.");
        }

        return declared == 0 ? available : (int)declared;
    }
}
