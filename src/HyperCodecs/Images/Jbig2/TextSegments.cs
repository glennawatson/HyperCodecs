// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Reads a text region and its dictionary and table references.</summary>
internal static class TextSegments
{
    /// <summary>The flag selecting Huffman coding instead of arithmetic coding.</summary>
    private const ushort Huffman = 0x0001;

    /// <summary>The flag enabling refinement of individual symbol instances.</summary>
    private const ushort CanRefine = 0x0002;

    /// <summary>The flag selecting a top reference corner.</summary>
    private const ushort Top = 0x0010;

    /// <summary>The flag selecting a right reference corner.</summary>
    private const ushort Right = 0x0020;

    /// <summary>The flag specifying a vertical primary direction.</summary>
    private const ushort Transposed = 0x0040;

    /// <summary>The flag selecting a black initial pixel.</summary>
    private const ushort Black = 0x0200;

    /// <summary>The flag selecting the compact refinement template.</summary>
    private const ushort CompactRefinement = 0x8000;

    /// <summary>The bit offset of the strip length selector.</summary>
    private const int StripShift = 2;

    /// <summary>The bit offset of the symbol combination operator.</summary>
    private const int OperationShift = 7;

    /// <summary>The number of bits below the signed delta after removing the high refinement bit.</summary>
    private const int SignedDeltaShift = 11;

    /// <summary>The mask selecting one of four values in a two-bit field.</summary>
    private const ushort TwoBits = 0x0003;

    /// <summary>Decodes a text region using the exports of its referred-to dictionaries.</summary>
    /// <param name="segment">The text segment descriptor.</param>
    /// <param name="sources">The page and global streams containing text and dictionaries.</param>
    /// <param name="page">The page's composition settings.</param>
    /// <param name="storage">The dictionaries available to this page.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed bitmap and its rental.</returns>
    internal static RegionBitmap Decode(in Jbig2Segment segment, Jbig2Sources sources, PageInformation page, scoped ref SymbolStorage storage, CancellationToken cancellationToken)
    {
        var data = sources.Page.Slice(segment.DataOffset, segment.DataLength);
        var region = GenericRegions.ReadHeader(data, streamingLength: false, page, replaceRequired: false);
        data = data[SegmentPayloads.GenericFlagsOffset..];
        var settings = ReadSettings(region.Size, ref data, out var huffman);
        var available = storage.Collect(segment, sources, cancellationToken);
        if (huffman is not { } flags)
        {
            return DecodeBitmap(data, region, settings, available, cancellationToken);
        }

        HuffmanTableReferences references = default;
        var tables = HuffmanTableReferences.AsSpan(ref references);
        var count = storage.CollectTables(segment, sources, tables, cancellationToken);
        return HuffmanTextRegions.Decode(data, region, settings, flags, available, tables[..count], cancellationToken);
    }

    /// <summary>Reads text flags, optional refinement offsets and the declared instance count.</summary>
    /// <param name="size">The bitmap dimensions.</param>
    /// <param name="data">The flags and entropy data, advanced to the first encoded byte.</param>
    /// <param name="huffman">The Huffman table selectors, or null for arithmetic text.</param>
    /// <returns>The text and refinement settings.</returns>
    /// <exception cref="InvalidDataException">The declared count exceeds the supported integer range.</exception>
    private static TextSettings ReadSettings(ImageSize size, ref ReadOnlySpan<byte> data, out ushort? huffman)
    {
        var offset = 0;
        var flags = BinaryPrimitives.ReadUInt16BigEndian(SegmentHeaders.Take(data, ref offset, sizeof(ushort)));
        huffman = (flags & Huffman) == 0
            ? null
            : BinaryPrimitives.ReadUInt16BigEndian(SegmentHeaders.Take(data, ref offset, sizeof(ushort)));

        data = data[offset..];
        RefinementSettings? refinement = (flags & CanRefine) == 0
            ? null
            : RefinementBitmaps.ReadSettings(ref data, (flags & CompactRefinement) != 0, typical: false);
        offset = 0;
        var instances = BinaryPrimitives.ReadUInt32BigEndian(SegmentHeaders.Take(data, ref offset, sizeof(uint)));
        if (instances > Math.Max((long)size.Width * size.Height, Jbig2Limits.MinimumInstanceLimit))
        {
            throw new InvalidDataException("The JBIG2 text instance count exceeds what the region can hold.");
        }

        data = data[offset..];
        return new(
            size,
            (int)instances,
            1 << ((flags >> StripShift) & TwoBits),
            (flags & Right) != 0,
            (flags & Top) == 0,
            (flags & Transposed) != 0,
            (byte)((flags >> OperationShift) & TwoBits),
            (flags & Black) != 0,
            (short)(flags << 1) >> SignedDeltaShift,
            refinement);
    }

    /// <summary>Creates segment-local arithmetic contexts and decodes the text output.</summary>
    /// <param name="data">The arithmetic data.</param>
    /// <param name="region">The page placement.</param>
    /// <param name="settings">The symbol placement settings.</param>
    /// <param name="symbols">The available symbol bitmaps.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed bitmap and its rental.</returns>
    private static RegionBitmap DecodeBitmap(
        ReadOnlySpan<byte> data,
        GenericRegion region,
        in TextSettings settings,
        ReadOnlySpan<SymbolBitmap> symbols,
        CancellationToken cancellationToken)
    {
        var decoder = new ArithmeticDecoder(data);
        Span<byte> inlineIdentifiers = stackalloc byte[ArithmeticSymbolIdentifiers.InlineCount];
        using var identifiers = new ArithmeticSymbolIdentifiers(settings.Instances == 0 ? 0 : symbols.Length, inlineIdentifiers);
        Span<byte> integers = stackalloc byte[ArithmeticIntegers.StateCount];
        Span<byte> refinements = stackalloc byte[RefinementBitmaps.ContextCount];
        integers.Clear();
        refinements.Clear();
        var states = new TextStates(symbols, identifiers, integers, refinements);
        var bitmap = RegionBitmap.Rent(region);
        try
        {
            TextArithmetic.Decode(ref decoder, settings, states, bitmap.Pixels, cancellationToken);
            return bitmap;
        }
        catch
        {
            bitmap.Release();
            throw;
        }
    }
}
