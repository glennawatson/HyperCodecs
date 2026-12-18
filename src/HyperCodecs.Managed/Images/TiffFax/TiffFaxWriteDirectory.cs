// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images.TiffFax;

/// <summary>Writes the classic little-endian directory and external values for a single TIFF-FX page.</summary>
internal static class TiffFaxWriteDirectory
{
    /// <summary>The encoded directory size, including the entry count and next directory pointer.</summary>
    internal const int DirectoryBytes = sizeof(ushort) + (EntryCount * ClassicTiffFields.EntryBytes) + sizeof(uint);

    /// <summary>The encoded size of one unsigned rational.</summary>
    internal const int RationalBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The bytes of directory and external resolution information before a strip.</summary>
    internal const int PageMetadataBytes = DirectoryBytes + RationalBytes + RationalBytes;

    /// <summary>The number of sorted baseline and fax-specific entries per page.</summary>
    private const ushort EntryCount = 16;

    /// <summary>The number of values in the page number and page count field.</summary>
    private const uint PageNumberValues = 2;

    /// <summary>The first bit of the second packed SHORT value.</summary>
    private const int UpperShortShift = 16;

    /// <summary>Starts a new TIFF-FX file, with its first directory directly after the header.</summary>
    /// <param name="destination">The writer positioned at the start of a new document.</param>
    internal static void WriteHeader(IBufferWriter<byte> destination)
    {
        var header = destination.GetSpan(TiffFaxInput.HeaderLength);
        "II*\0"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[sizeof(uint)..], TiffFaxInput.HeaderLength);
        destination.Advance(TiffFaxInput.HeaderLength);
    }

    /// <summary>Writes the sorted directory followed by both out-of-line resolution values.</summary>
    /// <param name="destination">The writer positioned at this page's directory.</param>
    /// <param name="page">The page's dimensions and sampling density.</param>
    /// <param name="layout">The page's offsets and numbering within the document.</param>
    /// <param name="nextOffset">The next directory's address, or zero on the last page.</param>
    internal static void WritePage(IBufferWriter<byte> destination, in TiffFaxPageSource page, TiffFaxWriteDirectoryLayout layout, uint nextOffset)
    {
        var metadata = destination.GetSpan(PageMetadataBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(metadata, EntryCount);
        var nextPointer = WriteEntries(metadata[sizeof(ushort)..], page.Size, layout);
        BinaryPrimitives.WriteUInt32LittleEndian(nextPointer, nextOffset);
        ClassicTiffFields.WriteResolution(metadata[DirectoryBytes..], page.HorizontalDotsPerInch);
        ClassicTiffFields.WriteResolution(metadata[(DirectoryBytes + RationalBytes)..], page.VerticalDotsPerInch);
        destination.Advance(PageMetadataBytes);
    }

    /// <summary>Writes the fields common to every page, selecting the compression and option tags together.</summary>
    /// <param name="entries">Storage beginning at the first entry slot.</param>
    /// <param name="size">The bilevel image dimensions.</param>
    /// <param name="layout">The page's offsets, numbering, and profile.</param>
    /// <returns>The remaining bytes beginning at the next directory pointer.</returns>
    private static Span<byte> WriteEntries(Span<byte> entries, ImageSize size, TiffFaxWriteDirectoryLayout layout)
    {
        var compression = layout.Minimal ? TiffFaxPage.Group3Compression : TiffFaxPage.Group4Compression;
        var fillOrder = layout.Minimal ? TiffFaxPage.LeastSignificantFirst : 1;
        var options = layout.Minimal ? TiffFaxTag.T4Options : TiffFaxTag.T6Options;

        // RFC 3949 §§2.2.1, 3.2 and 4.2: one white-is-zero strip with no uncompressed coding extensions.
        entries = WriteScalar(entries, TiffFaxTag.NewSubfileType, TiffFaxField.Long, TiffFaxPage.DocumentPage);
        entries = WriteScalar(entries, TiffFaxTag.ImageWidth, TiffFaxField.Long, (uint)size.Width);
        entries = WriteScalar(entries, TiffFaxTag.ImageLength, TiffFaxField.Long, (uint)size.Height);
        entries = WriteScalar(entries, TiffFaxTag.BitsPerSample, TiffFaxField.Short, 1);
        entries = WriteScalar(entries, TiffFaxTag.Compression, TiffFaxField.Short, compression);
        entries = WriteScalar(entries, TiffFaxTag.PhotometricInterpretation, TiffFaxField.Short, 0);
        entries = WriteScalar(entries, TiffFaxTag.FillOrder, TiffFaxField.Short, fillOrder);
        entries = WriteScalar(entries, TiffFaxTag.StripOffsets, TiffFaxField.Long, layout.StripOffset);
        entries = WriteScalar(entries, TiffFaxTag.SamplesPerPixel, TiffFaxField.Short, 1);
        entries = WriteScalar(entries, TiffFaxTag.RowsPerStrip, TiffFaxField.Long, (uint)size.Height);
        entries = WriteScalar(entries, TiffFaxTag.StripByteCounts, TiffFaxField.Long, (uint)layout.StripLength);
        entries = WriteScalar(entries, TiffFaxTag.XResolution, TiffFaxField.Rational, layout.HorizontalOffset);
        entries = WriteScalar(entries, TiffFaxTag.YResolution, TiffFaxField.Rational, layout.VerticalOffset);
        entries = WriteScalar(entries, options, TiffFaxField.Long, 0);
        entries = WriteScalar(entries, TiffFaxTag.ResolutionUnit, TiffFaxField.Short, TiffFaxResolution.Inch);
        var pageNumber = (uint)layout.PageIndex | ((uint)layout.PageCount << UpperShortShift);
        return WriteEntry(entries, TiffFaxTag.PageNumber, TiffFaxField.Short, PageNumberValues, pageNumber);
    }

    /// <summary>Writes a one-element field, including its external offset if the field is rational.</summary>
    /// <param name="entry">The destination starting at one entry.</param>
    /// <param name="tag">The field identifier.</param>
    /// <param name="kind">The TIFF field type.</param>
    /// <param name="value">The field's inline value or file offset.</param>
    /// <returns>The destination starting at the next entry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Span<byte> WriteScalar(Span<byte> entry, TiffFaxTag tag, TiffFaxField kind, uint value) =>
        WriteEntry(entry, tag, kind, 1, value);

    /// <summary>Writes one complete little-endian directory entry.</summary>
    /// <param name="entry">The destination starting at one entry.</param>
    /// <param name="tag">The field identifier.</param>
    /// <param name="kind">The TIFF field type.</param>
    /// <param name="count">The number of elements.</param>
    /// <param name="value">The packed four-byte value slot.</param>
    /// <returns>The destination starting at the next entry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Span<byte> WriteEntry(Span<byte> entry, TiffFaxTag tag, TiffFaxField kind, uint count, uint value) =>
        ClassicTiffFields.WriteEntry(entry, (ushort)tag, (TiffFieldType)kind, count, value);
}
