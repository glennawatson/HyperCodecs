// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Reads the segment fields defined in T.88 section 7.2.</summary>
internal static class SegmentHeaders
{
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The mask for the segment type in the header flags.</summary>
    private const byte TypeMask = 0x3F;

    /// <summary>The flag marking four-byte page association.</summary>
    private const byte WidePageFlag = 0x40;

    /// <summary>The number of low-order bits in the short reference-count byte.</summary>
    private const int RetentionBits = 5;

    /// <summary>The mask for the count in the extended reference-count field.</summary>
    private const uint LongCountMask = 0x1FFF_FFFF;

    /// <summary>The prefix indicating an extended reference count.</summary>
    private const int LongCountPrefix = 7;

    /// <summary>The highest segment number that can refer to byte-sized identifiers.</summary>
    private const uint ByteReferences = byte.MaxValue + 1U;

    /// <summary>The highest segment number that can refer to two-byte identifiers.</summary>
    private const uint ShortReferences = ushort.MaxValue + 1U;

    /// <summary>Reads one header and advances to its end.</summary>
    /// <param name="source">Bytes containing the complete header.</param>
    /// <param name="offset">The header start, advanced to the next byte.</param>
    /// <param name="cancellationToken">Cancels parsing the reference list.</param>
    /// <returns>The parsed header.</returns>
    internal static SegmentHeader Read(ReadOnlySpan<byte> source, ref int offset, CancellationToken cancellationToken)
    {
        var number = BinaryPrimitives.ReadUInt32BigEndian(Take(source, ref offset, sizeof(uint)));
        var flags = Take(source, ref offset, 1)[0];
        var count = ReadCount(source, ref offset);
        var referenceOffset = offset;
        ReadReferences(source, ref offset, number, count, cancellationToken);
        var page = (flags & WidePageFlag) == 0
            ? Take(source, ref offset, 1)[0]
            : BinaryPrimitives.ReadUInt32BigEndian(Take(source, ref offset, sizeof(uint)));
        var length = BinaryPrimitives.ReadUInt32BigEndian(Take(source, ref offset, sizeof(uint)));
        return new(number, (byte)(flags & TypeMask), page, length, referenceOffset, count);
    }

    /// <summary>Reads a reference from a segment located in the supplied source.</summary>
    /// <param name="source">The original containing bytes.</param>
    /// <param name="segment">A segment located by the reader.</param>
    /// <param name="index">The zero-based reference index.</param>
    /// <returns>The referred-to segment number.</returns>
    internal static uint GetReference(ReadOnlySpan<byte> source, in Jbig2Segment segment, int index)
    {
        var width = GetReferenceWidth(segment.Number);
        return ReadReference(source[(segment.ReferenceOffset + (index * width))..], width);
    }

    /// <summary>Advances through a bounded number of bytes.</summary>
    /// <param name="source">The bytes being parsed.</param>
    /// <param name="offset">The start, advanced by the byte count.</param>
    /// <param name="length">The byte count.</param>
    /// <returns>The bytes consumed.</returns>
    /// <exception cref="InvalidDataException">Fewer bytes remain than were requested.</exception>
    internal static ReadOnlySpan<byte> Take(ReadOnlySpan<byte> source, ref int offset, int length)
    {
        if (length > source.Length - offset)
        {
            throw new InvalidDataException("The JBIG2 segment is truncated.");
        }

        var value = source.Slice(offset, length);
        offset += length;
        return value;
    }

    /// <summary>Consumes the count and retention flags in either header form.</summary>
    /// <param name="source">The bytes being parsed.</param>
    /// <param name="offset">The start of the reference count, advanced past the retention flags.</param>
    /// <returns>The number of references.</returns>
    /// <exception cref="InvalidDataException">The reference count or retention flags are invalid.</exception>
    private static int ReadCount(ReadOnlySpan<byte> source, ref int offset)
    {
        var start = offset;
        var flags = Take(source, ref offset, 1)[0];
        var count = flags >> RetentionBits;
        if (count == LongCountPrefix)
        {
            offset = start;
            return ReadLongCount(source, ref offset);
        }

        if (count >= RetentionBits || (flags & ((1 << RetentionBits) - (1 << (count + 1)))) != 0)
        {
            throw new InvalidDataException("The JBIG2 segment reference flags are invalid.");
        }

        return count;
    }

    /// <summary>Reads the long form used when there are more than four references.</summary>
    /// <param name="source">The bytes being parsed.</param>
    /// <param name="offset">The count's location, advanced past the retention flags.</param>
    /// <returns>The number of references.</returns>
    /// <exception cref="InvalidDataException">The extended count must use the short representation.</exception>
    private static int ReadLongCount(ReadOnlySpan<byte> source, ref int offset)
    {
        var count = (int)(BinaryPrimitives.ReadUInt32BigEndian(Take(source, ref offset, sizeof(uint))) & LongCountMask);
        if (count < RetentionBits)
        {
            throw new InvalidDataException("The JBIG2 extended reference count is too small.");
        }

        _ = Take(source, ref offset, (count / ByteBits) + 1);
        return count;
    }

    /// <summary>Consumes the reference identifiers and rejects forward references.</summary>
    /// <param name="source">The bytes being parsed.</param>
    /// <param name="offset">The start of the reference list.</param>
    /// <param name="number">The referring segment's number.</param>
    /// <param name="count">The number of references.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <exception cref="InvalidDataException">A reference points to the current or a later segment.</exception>
    private static void ReadReferences(ReadOnlySpan<byte> source, ref int offset, uint number, int count, CancellationToken cancellationToken)
    {
        var width = GetReferenceWidth(number);
        var references = Take(source, ref offset, count * width);
        for (var index = 0; index < references.Length; index += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reference = ReadReference(references[index..], width);
            if (reference >= number)
            {
                throw new InvalidDataException("A JBIG2 segment may only refer to lower segment numbers.");
            }
        }
    }

    /// <summary>Gets the width of a reference number from the referring segment's number.</summary>
    /// <param name="number">The referring segment's number.</param>
    /// <returns>The encoded width in bytes.</returns>
    private static int GetReferenceWidth(uint number) => number switch
    {
        <= ByteReferences => sizeof(byte),
        <= ShortReferences => sizeof(ushort),
        _ => sizeof(uint),
    };

    /// <summary>Reads a bounded segment number encoded with the given width.</summary>
    /// <param name="source">The remaining bytes in the reference list.</param>
    /// <param name="width">The number of bytes in a reference.</param>
    /// <returns>The referenced number.</returns>
    private static uint ReadReference(ReadOnlySpan<byte> source, int width) => width switch
    {
        sizeof(byte) => source[0],
        sizeof(ushort) => BinaryPrimitives.ReadUInt16BigEndian(source),
        _ => BinaryPrimitives.ReadUInt32BigEndian(source),
    };
}
