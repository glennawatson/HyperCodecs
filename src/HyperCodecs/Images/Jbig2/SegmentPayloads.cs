// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Resolves payload bounds for fixed-length and streaming segments.</summary>
internal static class SegmentPayloads
{
    /// <summary>The T.88 symbol dictionary segment type.</summary>
    internal const byte SymbolDictionary = 0;

    /// <summary>The T.88 intermediate text region segment type.</summary>
    internal const byte IntermediateText = 4;

    /// <summary>The T.88 immediate text region segment type.</summary>
    internal const byte ImmediateText = 6;

    /// <summary>The T.88 immediate lossless text region segment type.</summary>
    internal const byte LosslessText = 7;

    /// <summary>The T.88 pattern dictionary segment type.</summary>
    internal const byte PatternDictionary = 16;

    /// <summary>The T.88 intermediate halftone region segment type.</summary>
    internal const byte IntermediateHalftone = 20;

    /// <summary>The T.88 immediate halftone region segment type.</summary>
    internal const byte ImmediateHalftone = 22;

    /// <summary>The T.88 immediate lossless halftone region segment type.</summary>
    internal const byte LosslessHalftone = 23;

    /// <summary>The T.88 intermediate generic region segment type.</summary>
    internal const byte IntermediateGeneric = 36;

    /// <summary>The T.88 immediate generic region segment type.</summary>
    internal const byte ImmediateGeneric = 38;

    /// <summary>The T.88 lossless immediate generic region segment type.</summary>
    internal const byte LosslessGeneric = 39;

    /// <summary>The T.88 intermediate refinement region segment type.</summary>
    internal const byte IntermediateRefinement = 40;

    /// <summary>The T.88 immediate refinement region segment type.</summary>
    internal const byte ImmediateRefinement = 42;

    /// <summary>The T.88 immediate lossless refinement region segment type.</summary>
    internal const byte LosslessRefinement = 43;

    /// <summary>The T.88 page information segment type.</summary>
    internal const byte PageInformation = 48;

    /// <summary>The T.88 end-of-page segment type.</summary>
    internal const byte EndOfPage = 49;

    /// <summary>The T.88 end-of-stripe segment type.</summary>
    internal const byte EndOfStripe = 50;

    /// <summary>The T.88 end-of-file segment type.</summary>
    internal const byte EndOfFile = 51;

    /// <summary>The T.88 profiles segment type.</summary>
    internal const byte Profiles = 52;

    /// <summary>The T.88 custom Huffman table segment type.</summary>
    internal const byte CodedTable = 53;

    /// <summary>The T.88 extension segment type.</summary>
    internal const byte Extension = 62;

    /// <summary>The offset of the generic region encoding flags.</summary>
    internal const int GenericFlagsOffset = 17;

    /// <summary>The length of the fixed portion of the generic region header.</summary>
    internal const int GenericHeaderLength = GenericFlagsOffset + 1;

    /// <summary>The arithmetic generic template mask after shifting down one bit.</summary>
    internal const byte TemplateMask = 0x03;

    /// <summary>The flag indicating doubly modified read instead of arithmetic coding.</summary>
    internal const byte ModifiedModifiedReadFlag = 0x01;

    /// <summary>The generic region flag selecting the extended template zero (T.88 §7.4.6.2).</summary>
    internal const byte ExtendedTemplate = 0x10;

    /// <summary>The adaptive coordinate bytes enumerated by T.88 §7.4.6.3 and Figure 50.</summary>
    internal const int ExtendedTemplateBytes = 24;

    /// <summary>The length of the unknown-length region's marker and row count.</summary>
    internal const int RegionTrailerLength = sizeof(ushort) + sizeof(uint);

    /// <summary>The payload size used when the encoder does not know its length upfront.</summary>
    internal const uint UnknownLength = uint.MaxValue;

    /// <summary>Gets the payload length within the supplied span.</summary>
    /// <param name="header">The segment header.</param>
    /// <param name="source">Input starting at the first payload byte.</param>
    /// <param name="cancellationToken">Cancels scanning a streaming payload.</param>
    /// <returns>The resolved byte count.</returns>
    /// <exception cref="InvalidDataException">The segment extends beyond the input.</exception>
    internal static int GetLength(SegmentHeader header, ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        ValidateMarkerSegment(header);
        if (header.DataLength == UnknownLength)
        {
            return ReadStreamingLength(header.Type, source, cancellationToken);
        }

        if (header.DataLength > source.Length)
        {
            throw new InvalidDataException("The JBIG2 segment payload is truncated.");
        }

        return (int)header.DataLength;
    }

    /// <summary>Gets the number of bytes occupied by the arithmetic template offsets.</summary>
    /// <param name="flags">The generic region encoding flags.</param>
    /// <returns>The number of template offset bytes.</returns>
    internal static int GetTemplateBytes(byte flags)
    {
        if (((flags >> 1) & TemplateMask) != 0)
        {
            return sizeof(ushort);
        }

        // Figure 50 defines twelve X/Y pairs, bytes 0 to 23, despite the byte count printed in the prose.
        return (flags & ExtendedTemplate) == 0 ? sizeof(ulong) : ExtendedTemplateBytes;
    }

    /// <summary>Checks page and file marker segment placement fields.</summary>
    /// <param name="header">The segment header.</param>
    /// <exception cref="InvalidDataException">A page or file end marker has invalid header fields.</exception>
    private static void ValidateMarkerSegment(SegmentHeader header)
    {
        if (header.Type is EndOfFile or EndOfPage && (header.DataLength != 0 || header.ReferenceCount != 0))
        {
            throw new InvalidDataException("A JBIG2 end marker must have no data or references.");
        }

        if (header.Type == EndOfFile && header.Page != 0)
        {
            throw new InvalidDataException("The JBIG2 end-of-file segment cannot be associated with a page.");
        }

        if (header.Page == 0 && IsPageSegment(header.Type))
        {
            throw new InvalidDataException("A JBIG2 page segment has no page association.");
        }
    }

    /// <summary>Identifies segments that must belong to a page.</summary>
    /// <param name="type">The T.88 segment type.</param>
    /// <returns>True for regions and page markers.</returns>
    private static bool IsPageSegment(byte type) =>
        type is >= IntermediateText and <= LosslessText or IntermediateHalftone or ImmediateHalftone or LosslessHalftone
            or >= IntermediateGeneric and <= LosslessRefinement or PageInformation or EndOfPage or EndOfStripe;

    /// <summary>Finds the termination marker and checks the actual row count.</summary>
    /// <param name="type">The segment type.</param>
    /// <param name="source">Input starting at the first payload byte.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <returns>The payload length, including the trailer.</returns>
    /// <exception cref="InvalidDataException">The streaming length or termination marker is invalid.</exception>
    private static int ReadStreamingLength(byte type, ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (type != ImmediateGeneric || source.Length < GenericHeaderLength + RegionTrailerLength)
        {
            throw new InvalidDataException("The JBIG2 segment has an invalid unknown length.");
        }

        const ushort ArithmeticMarker = 0xFFAC;
        var flags = source[GenericFlagsOffset];
        var modifiedModifiedRead = (flags & ModifiedModifiedReadFlag) != 0;
        var start = modifiedModifiedRead ? GenericHeaderLength : GenericHeaderLength + GetTemplateBytes(flags);
        var marker = modifiedModifiedRead ? (ushort)0 : ArithmeticMarker;
        for (var index = start; index <= source.Length - RegionTrailerLength; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (BinaryPrimitives.ReadUInt16BigEndian(source[index..]) != marker)
            {
                continue;
            }

            ValidateRowCount(source, index + sizeof(ushort));
            return index + RegionTrailerLength;
        }

        throw new InvalidDataException("The JBIG2 region termination marker is missing.");
    }

    /// <summary>Checks that the actual row count fits the height advertised by the region.</summary>
    /// <param name="source">The segment payload.</param>
    /// <param name="rowCountOffset">The actual row count offset.</param>
    /// <exception cref="InvalidDataException">The actual row count exceeds the declared height.</exception>
    private static void ValidateRowCount(ReadOnlySpan<byte> source, int rowCountOffset)
    {
        var height = BinaryPrimitives.ReadUInt32BigEndian(source[sizeof(uint)..]);
        var rowCount = BinaryPrimitives.ReadUInt32BigEndian(source[rowCountOffset..]);
        if (rowCount > height)
        {
            throw new InvalidDataException("The JBIG2 region row count exceeds its declared height.");
        }
    }
}
