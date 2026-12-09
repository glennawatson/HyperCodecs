// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Writes a single T.88 page with a lossless generic region.</summary>
internal static class Jbig2Encoder
{
    /// <summary>The size of the segment header with a short association and no references.</summary>
    internal const int SegmentHeaderLength = SegmentLengthOffset + sizeof(uint);

    /// <summary>The size of the page information payload from T.88 §7.4.8.</summary>
    internal const int PageInformationLength = 19;

    /// <summary>The segment header and bitmap geometry before a doubly modified read payload.</summary>
    internal const int GenericSegmentPrefixLength = SegmentHeaderLength + SegmentPayloads.GenericHeaderLength;

    /// <summary>The standalone identifier from T.88 Annex D.4.1.</summary>
    private const ulong Signature = 0x974A_4232_0D0A_1A0A;

    /// <summary>Sequential organization with the number of pages present.</summary>
    private const byte Sequential = 0x01;

    /// <summary>The page count and the association of every page-local segment.</summary>
    private const byte PageNumber = 1;

    /// <summary>The generic region's segment number.</summary>
    private const uint RegionNumber = 1;

    /// <summary>The end-of-page segment's number.</summary>
    private const uint EndOfPageNumber = RegionNumber + 1;

    /// <summary>The end-of-file segment's number.</summary>
    private const uint EndOfFileNumber = EndOfPageNumber + 1;

    /// <summary>The page is lossless with initial white pixels and the OR operator.</summary>
    private const byte LosslessPage = 0x01;

    /// <summary>The size of the standalone header with a known page count.</summary>
    private const int FileHeaderLength = sizeof(ulong) + 1 + sizeof(uint);

    /// <summary>The offset of the one-byte page association in a header without references.</summary>
    private const int PageAssociationOffset = sizeof(uint) + sizeof(ushort);

    /// <summary>The offset of the four-byte payload length.</summary>
    private const int SegmentLengthOffset = PageAssociationOffset + 1;

    /// <summary>The offset of page flags after the dimensions and resolutions.</summary>
    private const int PageFlagsOffset = sizeof(ulong) + sizeof(ulong);

    /// <summary>The offset of page information following its segment header.</summary>
    private const int PagePayloadOffset = SegmentHeaderLength;

    /// <summary>The offset of the generic region segment header.</summary>
    private const int RegionSegmentOffset = PagePayloadOffset + PageInformationLength;

    /// <summary>The size of the segment metadata before the fax codes.</summary>
    private const int PrefixLength = RegionSegmentOffset + GenericSegmentPrefixLength;

    /// <summary>The size of both trailing segment headers, without payloads.</summary>
    private const int SuffixLength = SegmentHeaderLength + SegmentHeaderLength;

    /// <summary>The maximum initial scratch rental for the doubly modified read payload.</summary>
    private const int InitialPayloadCapacity = 16 * 1024;

    /// <summary>The maximum byte count copied between cancellation checks.</summary>
    private const int CopyChunkSize = 64 * 1024;

    /// <summary>Appends a bilevel JBIG2 file from packed, top-down straight RGBA8.</summary>
    /// <param name="pixels">The exact RGBA8 bitmap. Samples below mid-grey after alpha composition onto white become black.</param>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="destination">The writer to receive the standalone file.</param>
    /// <param name="cancellationToken">Cancels encoding or writing. Cancellation during writing can leave partial output.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        var length = BilevelBitmap.GetStride(size.Width) * size.Height;
        using var payload = new FaxPayloadBuffer(Math.Min(length, InitialPayloadCapacity));
        var packed = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var bitmap = packed.AsSpan(0, length);
            Jbig2BilevelPacking.Pack(pixels, size, bitmap, vectorize: true, cancellationToken);
            CcittGroup4Encoder.Encode(bitmap, size, payload, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(packed);
        }

        WriteFile(size, payload.WrittenSpan, destination, SegmentPayloads.ModifiedModifiedReadFlag, false, cancellationToken);
    }

    /// <summary>Appends embedded JBIG2 segments from packed white-one PDF samples.</summary>
    /// <param name="pixels">The exact byte-aligned one-bit rows.</param>
    /// <param name="size">The visible page dimensions.</param>
    /// <param name="destination">The embedded stream's output.</param>
    /// <param name="cancellationToken">Cancels compression or writing.</param>
    internal static void EncodeEmbedded(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var length = new CcittFaxOptions(size, CcittFaxCompression.Group4, false).PackedByteCount;
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, length, nameof(pixels));
        var payload = new FaxPayloadStorage(Math.Min(length, InitialPayloadCapacity));
        try
        {
            CcittGroup4Encoder.Encode(pixels, size, false, new FaxPayloadWriter(ref payload), cancellationToken);
            WriteFile(size, payload.WrittenSpan, destination, SegmentPayloads.ModifiedModifiedReadFlag, true, cancellationToken);
        }
        finally
        {
            payload.Release();
        }
    }

    /// <summary>Appends an embedded page using generic arithmetic coding of packed white-one samples.</summary>
    /// <param name="pixels">The exact byte-aligned one-bit rows.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="destination">The embedded stream's output.</param>
    /// <param name="cancellationToken">Cancels compression or writing.</param>
    internal static void EncodeArithmeticEmbedded(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var length = new CcittFaxOptions(size, CcittFaxCompression.Group4, false).PackedByteCount;
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, length, nameof(pixels));
        var payload = new FaxPayloadStorage(Math.Min(length, InitialPayloadCapacity));
        try
        {
            _ = TryEncodeArithmeticPayload(pixels, size, ref payload, long.MaxValue, cancellationToken);
            WriteFile(size, payload.WrittenSpan, destination, GenericArithmeticRows.TypicalPrediction, true, cancellationToken);
        }
        finally
        {
            payload.Release();
        }
    }

    /// <summary>Writes adaptive coordinates and a complete arithmetic payload if it fits a candidate's byte budget.</summary>
    /// <param name="pixels">The validated packed white-one rows.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="payload">Empty reusable storage. May hold an incomplete payload on failure.</param>
    /// <param name="limit">The largest usable payload size, excluding the segment header and geometry.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>Whether the complete payload fits.</returns>
    internal static bool TryEncodeArithmeticPayload(ReadOnlySpan<byte> pixels, ImageSize size, scoped ref FaxPayloadStorage payload, long limit, CancellationToken token)
    {
        const int StagingBytes = 512;
        var adaptive = GenericArithmeticRows.AdaptivePixels;
        if (limit < adaptive.Length + sizeof(ushort))
        {
            return false;
        }

        adaptive.CopyTo(payload.GetSpan(adaptive.Length));
        payload.Advance(adaptive.Length);
        var count = GenericTemplate.GetContextCount(0);
        var table = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            var states = table.AsSpan(0, count);
            states.Clear();
            Span<byte> staging = stackalloc byte[StagingBytes];
            var encoder = new ArithmeticEncoder(ref payload, staging);
            if (!GenericArithmeticRows.TryWrite(pixels, size, ref encoder, states, limit, token))
            {
                return false;
            }

            encoder.Finish();
            return payload.WrittenSpan.Length <= limit;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(table);
        }
    }

    /// <summary>Copies a segment payload to its destination with bounded cancellation checks.</summary>
    /// <param name="payload">The byte-aligned segment payload.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels copying.</param>
    internal static void WritePayload(ReadOnlySpan<byte> payload, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!payload.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(payload.Length, CopyChunkSize);
            payload[..length].CopyTo(destination.GetSpan(length));
            destination.Advance(length);
            payload = payload[length..];
        }
    }

    /// <summary>Writes a lossless page information segment as specified in T.88 §7.4.8.</summary>
    /// <param name="header">Space for the segment header and payload.</param>
    /// <param name="number">The segment number.</param>
    /// <param name="size">The visible page dimensions.</param>
    /// <param name="lossless">Whether the segments reconstruct the original pixels.</param>
    internal static void WritePageInformation(Span<byte> header, uint number, ImageSize size, bool lossless)
    {
        WriteSegment(header, number, SegmentPayloads.PageInformation, PageNumber, PageInformationLength);
        var page = header[PagePayloadOffset..RegionSegmentOffset];
        page.Clear();
        WriteDimensions(page, size);
        page[PageFlagsOffset] = lossless ? LosslessPage : (byte)0;
    }

    /// <summary>Writes the header for a full-page lossless generic region.</summary>
    /// <param name="header">Space for the segment header and region metadata.</param>
    /// <param name="number">The segment number.</param>
    /// <param name="size">The visible bitmap dimensions.</param>
    /// <param name="payloadLength">The length of the adaptive offsets and coded payload.</param>
    /// <param name="flags">The generic region coding flags.</param>
    internal static void WriteGenericHeader(Span<byte> header, uint number, ImageSize size, uint payloadLength, byte flags)
    {
        WriteSegment(header, number, SegmentPayloads.LosslessGeneric, PageNumber, payloadLength + SegmentPayloads.GenericHeaderLength);
        var region = header[SegmentHeaderLength..GenericSegmentPrefixLength];
        region.Clear();
        WriteDimensions(region, size);
        region[SegmentPayloads.GenericFlagsOffset] = flags;
    }

    /// <summary>Writes a segment header with short references and a one-byte page association.</summary>
    /// <param name="header">Space for the segment header.</param>
    /// <param name="number">The segment number, no greater than 256.</param>
    /// <param name="type">The T.88 segment type.</param>
    /// <param name="page">The segment's page association, or zero for global use.</param>
    /// <param name="length">The payload length in bytes.</param>
    /// <param name="references">The zero to four referred-to segment numbers.</param>
    /// <param name="retained">The low retention bits.</param>
    internal static void WriteSegment(Span<byte> header, uint number, byte type, byte page, uint length, ReadOnlySpan<byte> references, byte retained)
    {
        const int ReferenceCountShift = 5;
        BinaryPrimitives.WriteUInt32BigEndian(header, number);
        header[sizeof(uint)] = type;
        header[PageAssociationOffset - 1] = (byte)((references.Length << ReferenceCountShift) | retained);
        references.CopyTo(header[PageAssociationOffset..]);
        header[PageAssociationOffset + references.Length] = page;
        BinaryPrimitives.WriteUInt32BigEndian(header[(SegmentLengthOffset + references.Length)..], length);
    }

    /// <summary>Writes two consecutive unsigned dimension fields in transmission order.</summary>
    /// <param name="destination">The page or region information.</param>
    /// <param name="size">The validated positive dimensions.</param>
    internal static void WriteDimensions(Span<byte> destination, ImageSize size)
    {
        BinaryPrimitives.WriteUInt32BigEndian(destination, (uint)size.Width);
        BinaryPrimitives.WriteUInt32BigEndian(destination[sizeof(uint)..], (uint)size.Height);
    }

    /// <summary>Writes the known-length segment payload between the file's prefix and end markers.</summary>
    /// <param name="size">The page dimensions.</param>
    /// <param name="payload">The complete generic region payload following its flags.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="flags">The generic region coding flags.</param>
    /// <param name="embedded">Whether to omit the header and end markers as required by PDF §7.4.7.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void WriteFile(ImageSize size, ReadOnlySpan<byte> payload, IBufferWriter<byte> destination, byte flags, bool embedded, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WritePrefix(size, (uint)payload.Length, destination, flags, embedded);
        WritePayload(payload, destination, cancellationToken);

        if (embedded)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        WriteSuffix(destination);
    }

    /// <summary>Writes the file header, page information and generic region metadata.</summary>
    /// <param name="size">The dimensions shared by the page and its single region.</param>
    /// <param name="payloadLength">The length of the generic region payload after its flags.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="flags">The generic region coding flags.</param>
    /// <param name="embedded">Whether to omit the standalone header.</param>
    private static void WritePrefix(ImageSize size, uint payloadLength, IBufferWriter<byte> destination, byte flags, bool embedded)
    {
        var header = embedded ? 0 : FileHeaderLength;
        var length = header + PrefixLength;
        var prefix = destination.GetSpan(length)[..length];
        if (!embedded)
        {
            BinaryPrimitives.WriteUInt64BigEndian(prefix, Signature);
            prefix[sizeof(ulong)] = Sequential;
            BinaryPrimitives.WriteUInt32BigEndian(prefix[(sizeof(ulong) + 1)..], PageNumber);
            prefix = prefix[header..];
        }

        WritePageInformation(prefix, 0, size, lossless: true);
        WriteGenericHeader(prefix[RegionSegmentOffset..], RegionNumber, size, payloadLength, flags);
        destination.Advance(length);
    }

    /// <summary>Closes the page and the file with empty marker segments.</summary>
    /// <param name="destination">The output writer.</param>
    private static void WriteSuffix(IBufferWriter<byte> destination)
    {
        var suffix = destination.GetSpan(SuffixLength)[..SuffixLength];
        WriteSegment(suffix, EndOfPageNumber, SegmentPayloads.EndOfPage, PageNumber, 0);
        WriteSegment(suffix[SegmentHeaderLength..], EndOfFileNumber, SegmentPayloads.EndOfFile, 0, 0);
        destination.Advance(SuffixLength);
    }

    /// <summary>Writes a segment header without references and with a one-byte page association.</summary>
    /// <param name="header">Space for the segment header.</param>
    /// <param name="number">The segment number in sequence.</param>
    /// <param name="type">The T.88 segment type.</param>
    /// <param name="page">The segment's page association, or zero for the file marker.</param>
    /// <param name="length">The payload length in bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteSegment(Span<byte> header, uint number, byte type, byte page, uint length) =>
        WriteSegment(header, number, type, page, length, [], 0);
}
