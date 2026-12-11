// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using static HyperCodecs.Images.Tiff.ClassicTiffFields;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes a single-page classic TIFF with straight-alpha RGBA8 samples.</summary>
internal static class TiffEncoder
{
    /// <summary>The recommended strip size in TIFF 6.0 section 7.</summary>
    private const int TargetStripBytes = 8_192;

    /// <summary>The number of strip lengths kept on the stack before renting an array.</summary>
    private const int StackStripCount = 64;

    /// <summary>The position of the first directory entry after the SHORT entry count.</summary>
    private const int FirstEntry = TiffDirectoryReader.ClassicHeaderSize + sizeof(ushort);

    /// <summary>Appends a little-endian TIFF without seeking or staging the raster.</summary>
    /// <param name="pixels">Top-down, packed straight-alpha RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions in pixels.</param>
    /// <param name="destination">The writer receiving the TIFF from its header onward.</param>
    /// <param name="cancellationToken">Cancels between bounded output writes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, TiffEncodingCompression.Uncompressed, cancellationToken);

    /// <summary>Appends a little-endian TIFF with the selected compression.</summary>
    /// <param name="pixels">Top-down, packed straight-alpha RGBA8 pixels.</param>
    /// <param name="size">The validated image dimensions in pixels.</param>
    /// <param name="destination">The writer receiving the TIFF from its header onward.</param>
    /// <param name="compression">The per-strip compression.</param>
    /// <param name="cancellationToken">Cancels strip sizing, compression and output.</param>
    /// <exception cref="ArgumentOutOfRangeException">The compression mode is not defined.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, TiffEncodingCompression compression, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        if (compression == TiffEncodingCompression.Default)
        {
            compression = TiffEncodingCompression.Uncompressed;
        }

        if (!IsSupportedCompression(compression))
        {
            throw new ArgumentOutOfRangeException(nameof(compression), compression, "Unsupported TIFF encoding compression.");
        }

        var rowBytes = size.Width * ImageSize.PixelBytes;
        var framed = compression is TiffEncodingCompression.Deflate or TiffEncodingCompression.Zstandard;
        var targetBytes = framed ? TiffDeflateRaster.TargetStripBytes : TargetStripBytes;
        var rowsPerStrip = Math.Clamp(targetBytes / rowBytes, 1, size.Height);
        var strips = new StripLayout(size, rowBytes, rowsPerStrip, compression);
        if (compression == TiffEncodingCompression.Uncompressed)
        {
            WriteHeader(destination, strips, [], cancellationToken);
            ImageBufferWrites.Write(pixels, destination, TargetStripBytes, cancellationToken);
            return;
        }

        if (framed)
        {
            EncodeFramed(pixels, destination, strips, cancellationToken);
            return;
        }

        EncodeCompressed(pixels, destination, strips, cancellationToken);
    }

    /// <summary>Checks whether the red-green-blue-alpha writer can write the selected strip compression.</summary>
    /// <param name="compression">The normalized writer compression.</param>
    /// <returns>Whether the compression has a writer.</returns>
    private static bool IsSupportedCompression(TiffEncodingCompression compression) =>
        compression is TiffEncodingCompression.Uncompressed or TiffEncodingCompression.PackBits or TiffEncodingCompression.Lzw
            or TiffEncodingCompression.Deflate or TiffEncodingCompression.Zstandard;

    /// <summary>Stages each zlib or Zstandard member once before writing the forward-only strip tables.</summary>
    /// <param name="pixels">The complete packed raster.</param>
    /// <param name="destination">The forward-only output writer.</param>
    /// <param name="strips">The strip layout.</param>
    /// <param name="cancellationToken">Cancels compression or output.</param>
    private static void EncodeFramed(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, StripLayout strips, CancellationToken cancellationToken)
    {
        int[]? rented = null;
        Span<int> lengths = strips.Count <= StackStripCount ? stackalloc int[StackStripCount] : (rented = ArrayPool<int>.Shared.Rent(strips.Count));
        try
        {
            lengths = lengths[..strips.Count];
            var stripBytes = strips.RowBytes * strips.RowsPerStrip;
            if (strips.Compression == TiffEncodingCompression.Deflate)
            {
                using var payload = new TiffStripPayload();
                TiffDeflateRaster.Encode(pixels, new(strips.RowBytes, stripBytes, 1), lengths, payload, cancellationToken);
                WriteFramed(destination, strips, lengths, ref payload.Buffer, cancellationToken);
                return;
            }

            TiffStripBuffer buffer = default;
            try
            {
                TiffZstandardRaster.Encode(pixels, stripBytes, 1, lengths, ref buffer, cancellationToken);
                WriteFramed(destination, strips, lengths, ref buffer, cancellationToken);
            }
            finally
            {
                buffer.Dispose();
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Writes strip metadata followed by the staged strip payload.</summary>
    /// <param name="destination">The forward-only output writer.</param>
    /// <param name="strips">The strip layout.</param>
    /// <param name="lengths">The encoded strip lengths.</param>
    /// <param name="buffer">The staged strip payload.</param>
    /// <param name="cancellationToken">Cancels output.</param>
    private static void WriteFramed(IBufferWriter<byte> destination, StripLayout strips, ReadOnlySpan<int> lengths, scoped ref TiffStripBuffer buffer, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(strips.PixelOffset + buffer.Length, uint.MaxValue, "pixels");
        WriteHeader(destination, strips, lengths, cancellationToken);
        buffer.CopyTo(destination, cancellationToken);
    }

    /// <summary>Sizes the strips before writing the directory, then reuses one strip buffer for output.</summary>
    /// <param name="pixels">The complete packed raster.</param>
    /// <param name="destination">The forward-only output writer.</param>
    /// <param name="strips">The strip geometry and compression.</param>
    /// <param name="cancellationToken">Cancels either compression pass.</param>
    private static void EncodeCompressed(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, StripLayout strips, CancellationToken cancellationToken)
    {
        int[]? rentedLengths = null;
        Span<int> lengths = strips.Count <= StackStripCount ? stackalloc int[StackStripCount] : (rentedLengths = ArrayPool<int>.Shared.Rent(strips.Count));
        byte[]? encoded = null;
        try
        {
            lengths = lengths[..strips.Count];
            encoded = ArrayPool<byte>.Shared.Rent(MeasureStrips(pixels, strips, lengths, cancellationToken));
            WriteHeader(destination, strips, lengths, cancellationToken);
            for (var strip = 0; strip < lengths.Length; strip++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var target = encoded.AsSpan(0, lengths[strip]);
                var written = CompressStrip(strips.Data(pixels, strip), strips, target, cancellationToken);
                ImageBufferWrites.Write(target[..written], destination, TargetStripBytes, cancellationToken);
            }
        }
        finally
        {
            if (encoded is not null)
            {
                ArrayPool<byte>.Shared.Return(encoded);
            }

            if (rentedLengths is not null)
            {
                ArrayPool<int>.Shared.Return(rentedLengths);
            }
        }
    }

    /// <summary>Records exact compressed lengths before writing anything to the non-seekable sink.</summary>
    /// <param name="pixels">The complete packed raster.</param>
    /// <param name="strips">The strip geometry and compression.</param>
    /// <param name="lengths">The space for each compressed strip length.</param>
    /// <param name="cancellationToken">Cancels the sizing pass.</param>
    /// <returns>The largest compressed strip length.</returns>
    private static int MeasureStrips(ReadOnlySpan<byte> pixels, StripLayout strips, Span<int> lengths, CancellationToken cancellationToken)
    {
        var fileLength = (long)strips.PixelOffset;
        var maximum = 0;
        for (var strip = 0; strip < lengths.Length; strip++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = CompressStrip(strips.Data(pixels, strip), strips, [], cancellationToken);
            lengths[strip] = length;
            maximum = Math.Max(maximum, length);
            fileLength += length;
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(fileLength, (long)uint.MaxValue, nameof(pixels));
        return maximum;
    }

    /// <summary>Runs the selected strip codec in sizing or writing mode.</summary>
    /// <param name="data">The current strip's packed pixels.</param>
    /// <param name="strips">The strip geometry and compression.</param>
    /// <param name="target">The exact-size destination, or empty for sizing.</param>
    /// <param name="cancellationToken">Cancels codec processing.</param>
    /// <returns>The compressed length of the strip.</returns>
    private static int CompressStrip(ReadOnlySpan<byte> data, StripLayout strips, Span<byte> target, CancellationToken cancellationToken) =>
        strips.Compression == TiffEncodingCompression.PackBits
            ? HyperCodecs.Compression.PackBits.Encode(data, strips.RowBytes, target, cancellationToken)
            : TiffLzwEncoder.Encode(data, strips.RowBytes, target, cancellationToken);

    /// <summary>Appends the fixed metadata and any out-of-line strip arrays.</summary>
    /// <param name="destination">The output writer.</param>
    /// <param name="strips">The strip geometry and compression.</param>
    /// <param name="lengths">The compressed lengths, or empty for the uncompressed geometry.</param>
    /// <param name="cancellationToken">Cancels metadata output.</param>
    private static void WriteHeader(IBufferWriter<byte> destination, StripLayout strips, ReadOnlySpan<int> lengths, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WriteMetadata(destination, strips, lengths);
        if (strips.Count <= 1)
        {
            return;
        }

        WriteStripTable(destination, strips, lengths, offsets: true, cancellationToken);
        WriteStripTable(destination, strips, lengths, offsets: false, cancellationToken);
    }

    /// <summary>Writes the header, single directory, and fixed out-of-line values.</summary>
    /// <param name="destination">The output writer.</param>
    /// <param name="strips">The strip geometry.</param>
    /// <param name="lengths">The compressed lengths, or empty for the uncompressed geometry.</param>
    private static void WriteMetadata(IBufferWriter<byte> destination, StripLayout strips, ReadOnlySpan<int> lengths)
    {
        var metadata = destination.GetSpan(strips.MetadataBytes)[..strips.MetadataBytes];

        // TIFF 6.0 section 2: little-endian signature, version 42, then the first image file directory offset.
        "II*\0"u8.CopyTo(metadata);
        BinaryPrimitives.WriteUInt32LittleEndian(metadata[sizeof(uint)..], TiffDirectoryReader.ClassicHeaderSize);
        BinaryPrimitives.WriteUInt16LittleEndian(metadata[TiffDirectoryReader.ClassicHeaderSize..], (ushort)strips.EntryCount);

        WriteDirectory(metadata[FirstEntry..], strips, lengths);
        for (var offset = strips.BitsOffset; offset < strips.XResolutionOffset; offset += sizeof(ushort))
        {
            BinaryPrimitives.WriteUInt16LittleEndian(metadata[offset..], TiffSampleLayout.ByteBits);
        }

        WriteResolution(metadata[strips.XResolutionOffset..], 1);
        WriteResolution(metadata[strips.YResolutionOffset..], 1);
        destination.Advance(strips.MetadataBytes);
    }

    /// <summary>Writes sorted image file directory entries and the zero next-directory pointer.</summary>
    /// <param name="entries">The span starting at the first directory entry.</param>
    /// <param name="strips">The strip geometry.</param>
    /// <param name="lengths">The compressed lengths, or empty for the uncompressed geometry.</param>
    private static void WriteDirectory(Span<byte> entries, StripLayout strips, ReadOnlySpan<int> lengths)
    {
        const uint UnassociatedAlpha = 2;
        var stripCount = (uint)strips.Count;

        // TIFF 6.0 sections 2 and 6: tags are sorted; an array larger than its slot uses an offset.
        entries = WriteEntry(entries, TiffTag.Width, TiffFieldType.Long, 1, (uint)strips.Size.Width);
        entries = WriteEntry(entries, TiffTag.Height, TiffFieldType.Long, 1, (uint)strips.Size.Height);
        entries = WriteEntry(entries, TiffTag.BitsPerSample, TiffFieldType.Short, ImageSize.PixelBytes, (uint)strips.BitsOffset);
        entries = WriteEntry(entries, TiffTag.Compression, TiffFieldType.Short, 1, (uint)strips.Compression);
        entries = WriteEntry(entries, TiffTag.Photometric, TiffFieldType.Short, 1, (uint)TiffPhotometric.RedGreenBlue);
        entries = WriteEntry(entries, TiffTag.StripOffsets, TiffFieldType.Long, stripCount, strips.Count == 1 ? strips.PixelOffset : (uint)strips.MetadataBytes);
        entries = WriteEntry(entries, TiffTag.SamplesPerPixel, TiffFieldType.Short, 1, ImageSize.PixelBytes);
        entries = WriteEntry(entries, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, (uint)strips.RowsPerStrip);
        entries = WriteEntry(entries, TiffTag.StripByteCounts, TiffFieldType.Long, stripCount, strips.ByteCountsSlot(lengths));
        entries = WriteEntry(entries, TiffTag.XResolution, TiffFieldType.Rational, 1, (uint)strips.XResolutionOffset);
        entries = WriteEntry(entries, TiffTag.YResolution, TiffFieldType.Rational, 1, (uint)strips.YResolutionOffset);
        entries = WriteEntry(entries, TiffTag.PlanarConfiguration, TiffFieldType.Short, 1, 1);

        // TIFF 6.0 sections 8 and 18: unitless resolution, and a fourth sample that does not premultiply red-green-blue.
        entries = WriteEntry(entries, TiffTag.ResolutionUnit, TiffFieldType.Short, 1, 1);
        if (strips.HasPredictor)
        {
            const uint HorizontalDifferencing = 2;
            entries = WriteEntry(entries, TiffTag.Predictor, TiffFieldType.Short, 1, HorizontalDifferencing);
        }

        entries = WriteEntry(entries, TiffTag.ExtraSamples, TiffFieldType.Short, 1, UnassociatedAlpha);
        BinaryPrimitives.WriteUInt32LittleEndian(entries, 0);
    }

    /// <summary>Appends one out-of-line strip array in bounded chunks.</summary>
    /// <param name="destination">The output writer.</param>
    /// <param name="strips">The strip geometry.</param>
    /// <param name="lengths">The compressed lengths, or empty for the uncompressed geometry.</param>
    /// <param name="offsets">Whether to write offsets rather than lengths.</param>
    /// <param name="cancellationToken">Cancels between chunks.</param>
    private static void WriteStripTable(IBufferWriter<byte> destination, StripLayout strips, ReadOnlySpan<int> lengths, bool offsets, CancellationToken cancellationToken)
    {
        var pixelOffset = strips.PixelOffset;
        var first = 0;
        while (first < strips.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(strips.Count - first, TargetStripBytes / sizeof(uint));
            var length = count * sizeof(uint);
            var table = destination.GetSpan(length);
            for (var index = 0; index < count; index++)
            {
                var stripBytes = strips.EncodedBytes(first + index, lengths);
                BinaryPrimitives.WriteUInt32LittleEndian(table[(index * sizeof(uint))..], offsets ? pixelOffset : stripBytes);
                pixelOffset += stripBytes;
            }

            destination.Advance(length);
            first += count;
        }
    }

    /// <summary>The row-aligned geometry and field representation of the image strips.</summary>
    /// <param name="Size">The dimensions of the image.</param>
    /// <param name="RowBytes">The bytes in each uncompressed row.</param>
    /// <param name="RowsPerStrip">The number of rows in each complete strip.</param>
    /// <param name="Compression">The normalized TIFF compression mode.</param>
    private readonly record struct StripLayout(ImageSize Size, int RowBytes, int RowsPerStrip, TiffEncodingCompression Compression)
    {
        /// <summary>The number of directory entries when no predictor is written.</summary>
        private const int BaseEntryCount = 14;

        /// <summary>The width of the BitsPerSample values for RGBA8.</summary>
        private const int BitsBytes = ImageSize.PixelBytes * sizeof(ushort);

        /// <summary>The width of an unsigned TIFF RATIONAL.</summary>
        private const int RationalBytes = sizeof(uint) + sizeof(uint);

        /// <summary>Gets the number of strips, including any short final strip.</summary>
        internal int Count => ((Size.Height - 1) / RowsPerStrip) + 1;

        /// <summary>Gets whether samples use the TIFF 6.0 section 14 predictor.</summary>
        internal bool HasPredictor => Compression is TiffEncodingCompression.Lzw or TiffEncodingCompression.Deflate;

        /// <summary>Gets the number of sorted entries in the image directory.</summary>
        internal int EntryCount => HasPredictor ? BaseEntryCount + 1 : BaseEntryCount;

        /// <summary>Gets the first out-of-line field, after the terminal next-image file directory offset.</summary>
        internal int BitsOffset => FirstEntry + (EntryCount * EntryBytes) + sizeof(uint);

        /// <summary>Gets the offset of the horizontal resolution value.</summary>
        internal int XResolutionOffset => BitsOffset + BitsBytes;

        /// <summary>Gets the offset of the vertical resolution value.</summary>
        internal int YResolutionOffset => XResolutionOffset + RationalBytes;

        /// <summary>Gets the length of the fixed metadata before the strip arrays.</summary>
        internal int MetadataBytes => YResolutionOffset + RationalBytes;

        /// <summary>Gets the offset of the first strip payload.</summary>
        internal uint PixelOffset => (uint)MetadataBytes + ArrayBytes + ArrayBytes;

        /// <summary>Gets the length of each strip array, or zero when the values fit inline.</summary>
        internal uint ArrayBytes => Count == 1 ? 0 : (uint)Count * sizeof(uint);

        /// <summary>Gets the stored byte count of a complete strip.</summary>
        private int FullBytes => RowBytes * RowsPerStrip;

        /// <summary>Returns the inline byte count or the offset of the StripByteCounts array.</summary>
        /// <param name="lengths">The compressed lengths, or empty for the uncompressed geometry.</param>
        /// <returns>The value for the tag's slot.</returns>
        internal uint ByteCountsSlot(ReadOnlySpan<int> lengths) => Count == 1 ? EncodedBytes(0, lengths) : (uint)(MetadataBytes + ArrayBytes);

        /// <summary>Returns the encoded length recorded in the strip tables.</summary>
        /// <param name="index">The zero-based strip index.</param>
        /// <param name="lengths">The compressed lengths, or empty for the uncompressed geometry.</param>
        /// <returns>The strip byte count.</returns>
        internal uint EncodedBytes(int index, ReadOnlySpan<int> lengths) => (uint)(lengths.IsEmpty ? StripBytes(index) : lengths[index]);

        /// <summary>Returns one uncompressed strip from the source.</summary>
        /// <param name="pixels">The complete packed raster.</param>
        /// <param name="index">The zero-based strip index.</param>
        /// <returns>The original bytes in the strip.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ReadOnlySpan<byte> Data(ReadOnlySpan<byte> pixels, int index) => pixels.Slice(index * FullBytes, StripBytes(index));

        /// <summary>Returns the strip length without padding the last strip.</summary>
        /// <param name="index">The zero-based strip index.</param>
        /// <returns>The number of bytes in this strip.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int StripBytes(int index) => Math.Min(FullBytes, (Size.Height * RowBytes) - (index * FullBytes));
    }
}
