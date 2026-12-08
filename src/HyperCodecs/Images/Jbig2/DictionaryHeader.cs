// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>The symbol counts and optional aggregate refinement mode of a symbol dictionary.</summary>
/// <param name="Exports">The number of symbols retained in the export list.</param>
/// <param name="Total">The total number of imported and newly decoded symbols.</param>
/// <param name="Refinement">The template for refinement and aggregation, if used.</param>
/// <param name="Flags">The flags from T.88 section 7.4.2.1.1.</param>
/// <param name="DataOffset">The offset of the coded symbol data.</param>
internal readonly record struct DictionaryHeader(int Exports, int Total, RefinementSettings? Refinement, ushort Flags, int DataOffset)
{
    /// <summary>The flag selecting Huffman coding.</summary>
    private const ushort HuffmanFlag = 0x0001;

    /// <summary>The flag enabling refinement and aggregation.</summary>
    private const ushort AggregateFlag = 0x0002;

    /// <summary>The flag importing contexts from the last referred-to dictionary.</summary>
    private const ushort UseFlag = 0x0100;

    /// <summary>The flag retaining contexts for later dictionaries.</summary>
    private const ushort RetainFlag = 0x0200;

    /// <summary>The first bit of the generic template selector.</summary>
    private const int GenericShift = 10;

    /// <summary>The flag selecting the compact refinement template.</summary>
    private const ushort CompactFlag = 0x1000;

    /// <summary>The flags allowed for direct Huffman coding.</summary>
    private const ushort HuffmanDirect = 0x007D;

    /// <summary>The flags allowed for Huffman refinement and aggregation.</summary>
    private const ushort HuffmanAggregate = 0x13FF;

    /// <summary>The flags allowed for direct arithmetic coding.</summary>
    private const ushort ArithmeticDirect = 0x0F00;

    /// <summary>The flags allowed for arithmetic refinement and aggregation.</summary>
    private const ushort ArithmeticAggregate = 0x1F02;

    /// <summary>The bits specifying the bitmap coding mode and template numbers.</summary>
    private const ushort ContextTemplateMask = 0x1C03;

    /// <summary>Gets whether the dictionary uses Huffman coding.</summary>
    internal bool Huffman => (Flags & HuffmanFlag) != 0;

    /// <summary>Gets whether a previous dictionary supplies the initial bitmap contexts.</summary>
    internal bool UsesContexts => (Flags & UseFlag) != 0;

    /// <summary>Gets whether this dictionary saves its final bitmap contexts.</summary>
    internal bool RetainsContexts => (Flags & RetainFlag) != 0;

    /// <summary>Gets whether the dictionary loads or saves bitmap contexts.</summary>
    internal bool TransfersContexts => (Flags & (UseFlag | RetainFlag)) != 0;

    /// <summary>Gets the generic template selector for arithmetic dictionaries.</summary>
    internal int GenericTemplate => (Flags >> GenericShift) & SegmentPayloads.TemplateMask;

    /// <summary>Gets the flag bits that must match when importing contexts.</summary>
    internal ushort ContextTemplates => (ushort)(Flags & ContextTemplateMask);

    /// <summary>Gets the length of the generic adaptive coordinates.</summary>
    internal int GenericOffsetsLength => Huffman ? 0 : GetGenericOffsetsLength(GenericTemplate);

    /// <summary>Reads the header shared by arithmetic and Huffman dictionaries.</summary>
    /// <param name="data">The complete dictionary payload.</param>
    /// <param name="imports">The number of previously decoded symbols used as input.</param>
    /// <returns>The checked symbol counts and template selectors.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or has invalid flags or counts.</exception>
    internal static DictionaryHeader Read(ReadOnlySpan<byte> data, int imports)
    {
        var position = 0;
        var flags = BinaryPrimitives.ReadUInt16BigEndian(SegmentHeaders.Take(data, ref position, sizeof(ushort)));
        var aggregate = (flags & AggregateFlag) != 0;
        var allowed = (flags & HuffmanFlag) == 0
            ? GetArithmeticFlags(aggregate)
            : GetHuffmanFlags(aggregate);
        if ((flags & ~allowed) != 0)
        {
            throw new InvalidDataException("The JBIG2 symbol dictionary has reserved flags.");
        }

        if ((flags & HuffmanFlag) == 0)
        {
            _ = SegmentHeaders.Take(data, ref position, GetGenericOffsetsLength((flags >> GenericShift) & SegmentPayloads.TemplateMask));
        }

        var body = data[position..];
        RefinementSettings? refinement = aggregate
            ? RefinementBitmaps.ReadSettings(ref body, (flags & CompactFlag) != 0, typical: false)
            : null;
        position = 0;
        var exports = BinaryPrimitives.ReadUInt32BigEndian(SegmentHeaders.Take(body, ref position, sizeof(uint)));
        var total = (long)imports + BinaryPrimitives.ReadUInt32BigEndian(SegmentHeaders.Take(body, ref position, sizeof(uint)));
        if (total > Jbig2Limits.MaximumDictionarySymbols || exports > total)
        {
            throw new InvalidDataException("The JBIG2 symbol dictionary declares inconsistent counts.");
        }

        return new((int)exports, (int)total, refinement, flags, data.Length - body.Length + position);
    }

    /// <summary>Gets the generic adaptive parameter length according to T.88 section 7.4.2.1.2.</summary>
    /// <param name="template">The generic template selector.</param>
    /// <returns>The number of signed coordinate bytes.</returns>
    private static int GetGenericOffsetsLength(int template) => template == 0 ? sizeof(ulong) : sizeof(ushort);

    /// <summary>Gets the valid flag mask for this arithmetic coding mode.</summary>
    /// <param name="aggregate">Whether the dictionary contains refinements or aggregates.</param>
    /// <returns>The allowed bits.</returns>
    private static ushort GetArithmeticFlags(bool aggregate) => aggregate ? ArithmeticAggregate : ArithmeticDirect;

    /// <summary>Gets the valid flag mask for this Huffman coding mode.</summary>
    /// <param name="aggregate">Whether the dictionary contains refinements or aggregates.</param>
    /// <returns>The allowed bits.</returns>
    private static ushort GetHuffmanFlags(bool aggregate) => aggregate ? HuffmanAggregate : HuffmanDirect;
}
