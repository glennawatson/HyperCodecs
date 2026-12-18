// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes Huffman text strips with direct or refined symbol instances.</summary>
internal static class HuffmanTextRegions
{
    /// <summary>The selectors allowed when symbol instance refinements are disabled.</summary>
    private const ushort DirectFlags = 0x003F;

    /// <summary>The reserved bit in the refinement-capable selector field.</summary>
    private const ushort ReservedFlag = 0x8000;

    /// <summary>The mask for each two-bit table selector.</summary>
    private const int SelectorMask = 0x03;

    /// <summary>The position of the subsequent symbol delta selector.</summary>
    private const int NextShift = 2;

    /// <summary>The position of the strip delta selector.</summary>
    private const int StripShift = 4;

    /// <summary>The position of the refinement width selector.</summary>
    private const int WidthShift = 6;

    /// <summary>The position of the refinement height selector.</summary>
    private const int HeightShift = 8;

    /// <summary>The position of the horizontal reference offset selector.</summary>
    private const int HorizontalShift = 10;

    /// <summary>The position of the vertical reference offset selector.</summary>
    private const int VerticalShift = 12;

    /// <summary>The flag selecting a custom refinement payload length table.</summary>
    private const ushort CustomLength = 0x4000;

    /// <summary>Gets the fixed numeric tables for the text region inside a dictionary symbol (T.88 Table 17).</summary>
    private static readonly HuffmanTextTables AggregateTables = new(
        StandardHuffmanTables.TableB6,
        StandardHuffmanTables.TableB8,
        StandardHuffmanTables.TableB11,
        new HuffmanRefinementTables(StandardHuffmanTables.TableB15, StandardHuffmanTables.TableB15, StandardHuffmanTables.TableB15, StandardHuffmanTables.TableB15, StandardHuffmanTables.TableB1));

    /// <summary>Decodes the Huffman code lengths and draws each symbol on a rented bitmap.</summary>
    /// <param name="data">The encoded symbol identifier table and text bits.</param>
    /// <param name="region">The location and size of this region on its page.</param>
    /// <param name="settings">The text placement settings.</param>
    /// <param name="flags">The Huffman table selectors.</param>
    /// <param name="symbols">The symbols imported by the region.</param>
    /// <param name="customTables">The coded Huffman table references.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed region bitmap.</returns>
    /// <exception cref="InvalidDataException">The unrefined region has refinement table selectors or reserved flags.</exception>
    internal static RegionBitmap Decode(
        ReadOnlySpan<byte> data,
        GenericRegion region,
        in TextSettings settings,
        ushort flags,
        ReadOnlySpan<SymbolBitmap> symbols,
        ReadOnlySpan<HuffmanTable> customTables,
        CancellationToken cancellationToken)
    {
        var refined = settings.Refinement.HasValue;
        var invalid = refined ? ReservedFlag : ushort.MaxValue ^ DirectFlags;
        if ((flags & invalid) != 0)
        {
            throw new InvalidDataException("The JBIG2 Huffman text flags use reserved selectors.");
        }

        var tables = SelectTables(flags, refined, customTables);
        var bitmap = RegionBitmap.Rent(region);
        try
        {
            DecodeBitmap(data, settings, tables, symbols, bitmap.Pixels, cancellationToken);
            return bitmap;
        }
        catch
        {
            bitmap.Release();
            throw;
        }
    }

    /// <summary>Draws a dictionary symbol from Huffman text strips using fixed-width identifiers.</summary>
    /// <param name="reader">The dictionary stream at the first strip coordinate.</param>
    /// <param name="settings">The aggregate's placement settings.</param>
    /// <param name="symbols">The symbols available so far in this dictionary.</param>
    /// <param name="identifierBits">The dictionary-wide identifier width.</param>
    /// <param name="output">The packed aggregate bitmap.</param>
    /// <param name="contexts">The shared dictionary refinement contexts.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void DecodeAggregate(
        scoped ref MostSignificantBitReader reader,
        in TextSettings settings,
        scoped ReadOnlySpan<SymbolBitmap> symbols,
        int identifierBits,
        scoped Span<byte> output,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        var state = new HuffmanTextState(symbols, contexts, output, [], [], identifierBits);
        DecodeStrips(ref reader, settings, AggregateTables, state, cancellationToken);
    }

    /// <summary>Resolves a fixed-width identifier against the symbols already available.</summary>
    /// <param name="reader">The dictionary stream at the identifier.</param>
    /// <param name="symbols">The imported and already decoded symbols.</param>
    /// <param name="identifierBits">The dictionary-wide identifier width.</param>
    /// <returns>The selected bitmap.</returns>
    /// <exception cref="InvalidDataException">The identifier refers to a symbol not yet available.</exception>
    internal static SymbolBitmap ReadFixedSymbol(scoped ref MostSignificantBitReader reader, scoped ReadOnlySpan<SymbolBitmap> symbols, int identifierBits)
    {
        var identifier = HuffmanTable.ReadBits(ref reader, identifierBits);
        if (identifier >= (uint)symbols.Length)
        {
            throw new InvalidDataException("The JBIG2 Huffman aggregate references an unavailable symbol.");
        }

        return symbols[(int)identifier];
    }

    /// <summary>Decodes a byte-aligned arithmetic refinement block of the declared size.</summary>
    /// <param name="reader">The Huffman stream at the payload length field.</param>
    /// <param name="sizeTable">The payload length table.</param>
    /// <param name="original">The reference symbol.</param>
    /// <param name="geometry">The dimensions and origin of the refinement.</param>
    /// <param name="settings">The refinement template.</param>
    /// <param name="contexts">The shared refinement contexts.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The refined bitmap and its rental.</returns>
    internal static SymbolBitmap DecodeRefinement(
        scoped ref MostSignificantBitReader reader,
        in HuffmanTable sizeTable,
        SymbolBitmap original,
        RefinementGeometry geometry,
        RefinementSettings settings,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        var length = sizeTable.ReadRequired(ref reader);
        var decoder = new ArithmeticDecoder(reader.ReadByteBlock(length));
        return TextArithmetic.Refine(ref decoder, original, geometry, settings, contexts, cancellationToken);
    }

    /// <summary>Resolves the coordinate tables in the order required by section 7.4.3.</summary>
    /// <param name="flags">The Huffman selector flags.</param>
    /// <param name="refined">Whether the region uses refinement tables.</param>
    /// <param name="customTables">The ordered coded table references.</param>
    /// <returns>The selected tables.</returns>
    private static HuffmanTextTables SelectTables(ushort flags, bool refined, ReadOnlySpan<HuffmanTable> customTables)
    {
        var select = new HuffmanTableSelection(customTables);
        var first = select.Select(flags & SelectorMask, StandardHuffmanTables.TableB6, StandardHuffmanTables.TableB7, null, false);
        var next = select.Select((flags >> NextShift) & SelectorMask, StandardHuffmanTables.TableB8, StandardHuffmanTables.TableB9, StandardHuffmanTables.TableB10, true);
        var strip = select.Select((flags >> StripShift) & SelectorMask, StandardHuffmanTables.TableB11, StandardHuffmanTables.TableB12, StandardHuffmanTables.TableB13, false);
        HuffmanRefinementTables? refinement = refined ? SelectRefinementTables(ref select, flags) : null;
        select.VerifyComplete();
        return new(first, next, strip, refinement);
    }

    /// <summary>Consumes refinement table references in the order specified by T.88 §7.4.3.1.6.</summary>
    /// <param name="select">The current selector cursor.</param>
    /// <param name="flags">The field containing the selector bits.</param>
    /// <returns>The selected refinement tables.</returns>
    private static HuffmanRefinementTables SelectRefinementTables(scoped ref HuffmanTableSelection select, ushort flags)
    {
        var width = SelectDelta(ref select, flags >> WidthShift);
        var height = SelectDelta(ref select, flags >> HeightShift);
        var x = SelectDelta(ref select, flags >> HorizontalShift);
        var y = SelectDelta(ref select, flags >> VerticalShift);
        var length = select.Select((flags & CustomLength) == 0 ? 0 : HuffmanTableSelection.Custom, StandardHuffmanTables.TableB1, null, null, false);
        return new(width, height, x, y, length);
    }

    /// <summary>Resolves a two-bit refinement delta selector.</summary>
    /// <param name="select">The current selector cursor.</param>
    /// <param name="flags">The selector in the low two bits.</param>
    /// <returns>The selected delta table.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static HuffmanTable SelectDelta(scoped ref HuffmanTableSelection select, int flags) =>
        select.Select(flags & SelectorMask, StandardHuffmanTables.TableB14, StandardHuffmanTables.TableB15, null, false);

    /// <summary>Initializes bounded scratch for the symbol prefixes and arithmetic contexts.</summary>
    /// <param name="data">The Huffman stream including the symbol code lengths.</param>
    /// <param name="settings">The text placement rules.</param>
    /// <param name="tables">The numeric field tables.</param>
    /// <param name="symbols">The available symbols in identifier order.</param>
    /// <param name="output">The packed text region.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeBitmap(
        ReadOnlySpan<byte> data,
        in TextSettings settings,
        in HuffmanTextTables tables,
        ReadOnlySpan<SymbolBitmap> symbols,
        Span<byte> output,
        CancellationToken cancellationToken)
    {
        Span<int> counts = stackalloc int[HuffmanSymbolCodes.LengthSlots];
        scoped Span<byte> contexts = [];
        if (settings.Refinement is { } template)
        {
            contexts = template.CompactTemplate
                ? stackalloc byte[RefinementBitmaps.CompactContextCount]
                : stackalloc byte[RefinementBitmaps.ContextCount];
            contexts.Clear();
        }

        int[]? rental = null;
        try
        {
            Span<int> identifiers = symbols.Length <= HuffmanSymbolCodes.StackSymbols
                ? stackalloc int[symbols.Length]
                : (rental = ArrayPool<int>.Shared.Rent(symbols.Length)).AsSpan(0, symbols.Length);
            var reader = new MostSignificantBitReader(data);
            var assigned = HuffmanSymbolCodes.Read(ref reader, counts, identifiers, cancellationToken);
            var state = new HuffmanTextState(symbols, contexts, output, counts, identifiers[..assigned], 0);
            DecodeStrips(ref reader, settings, tables, state, cancellationToken);
        }
        finally
        {
            if (rental is not null)
            {
                ArrayPool<int>.Shared.Return(rental);
            }
        }
    }

    /// <summary>Initializes the region and reads its text strips in order.</summary>
    /// <param name="reader">The Huffman symbol placement data.</param>
    /// <param name="settings">The text placement rules.</param>
    /// <param name="tables">The field and symbol identifier tables.</param>
    /// <param name="state">The available symbols, shared contexts and packed destination.</param>
    /// <param name="cancellationToken">Cancels drawing.</param>
    private static void DecodeStrips(
        scoped ref MostSignificantBitReader reader,
        in TextSettings settings,
        in HuffmanTextTables tables,
        scoped HuffmanTextState state,
        CancellationToken cancellationToken)
    {
        state.Output.Fill(settings.Black ? byte.MaxValue : (byte)0);
        var initial = tables.Strip.ReadRequired(ref reader);
        var cursor = new StripCursor(TextArithmetic.ValidateCoordinate(-(long)initial * settings.StripSize), 0, 0);
        while (cursor.Count < settings.Instances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            cursor = ReadStrip(ref reader, settings, tables, state, cursor, cancellationToken);
        }
    }

    /// <summary>Reads one nonempty strip up to its out-of-band terminator.</summary>
    /// <param name="reader">The Huffman symbol placement data.</param>
    /// <param name="settings">The text placement rules.</param>
    /// <param name="tables">The selected tables.</param>
    /// <param name="state">The available symbols, shared contexts and packed destination.</param>
    /// <param name="cursor">The coordinates and count after the last strip.</param>
    /// <param name="cancellationToken">Cancels drawing.</param>
    /// <returns>The new coordinates and number of decoded instances.</returns>
    /// <exception cref="InvalidDataException">The stream names an absent symbol or exceeds the advertised count.</exception>
    private static StripCursor ReadStrip(
        scoped ref MostSignificantBitReader reader,
        in TextSettings settings,
        in HuffmanTextTables tables,
        scoped HuffmanTextState state,
        StripCursor cursor,
        CancellationToken cancellationToken)
    {
        var strip = TextArithmetic.ValidateCoordinate(cursor.Across + ((long)tables.Strip.ReadRequired(ref reader) * settings.StripSize));
        var first = TextArithmetic.ValidateCoordinate((long)cursor.First + tables.First.ReadRequired(ref reader));
        var offsetBits = BitOperations.Log2((uint)settings.StripSize);
        var along = first;
        var count = cursor.Count;
        while (count < settings.Instances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var across = TextArithmetic.ValidateCoordinate((long)strip + HuffmanTable.ReadBits(ref reader, offsetBits));
            var advance = ReadInstance(ref reader, settings, tables, state, new(along, across), cancellationToken);
            count++;
            if (tables.Next.Read(ref reader) is not { } delta)
            {
                return new(strip, first, count);
            }

            along = TextArithmetic.ValidateCoordinate((long)along + advance + delta + settings.DeltaAlong);
        }

        throw new InvalidDataException("The JBIG2 Huffman strip exceeds the declared instance count.");
    }

    /// <summary>Draws a symbol or its bounded arithmetic refinement and returns the symbol advance.</summary>
    /// <param name="reader">The Huffman stream at the symbol identifier.</param>
    /// <param name="settings">The placement and rendering settings.</param>
    /// <param name="tables">The symbol and refinement tables.</param>
    /// <param name="state">The available symbols, shared contexts and packed destination.</param>
    /// <param name="point">The placement on the current strip.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The advance of the actual bitmap placed.</returns>
    private static int ReadInstance(
        scoped ref MostSignificantBitReader reader,
        in TextSettings settings,
        in HuffmanTextTables tables,
        scoped HuffmanTextState state,
        TextPoint point,
        CancellationToken cancellationToken)
    {
        var original = state.IdentifierBits == 0
            ? state.Symbols[state.Identifiers[HuffmanTable.ReadCanonicalIndex(ref reader, state.Counts, state.Identifiers.Length)]]
            : ReadFixedSymbol(ref reader, state.Symbols, state.IdentifierBits);
        if (tables.Refinement is not { } refinement || HuffmanTable.ReadBits(ref reader, 1) == 0)
        {
            return TextArithmetic.DrawInstance(original, settings, point, state.Output, cancellationToken);
        }

        var width = refinement.Width.ReadRequired(ref reader);
        var height = refinement.Height.ReadRequired(ref reader);
        var x = refinement.X.ReadRequired(ref reader);
        var y = refinement.Y.ReadRequired(ref reader);
        var geometry = RefinementGeometry.FromDeltas(original.Size, width, height, x, y);
        var refined = DecodeRefinement(ref reader, refinement.Size, original, geometry, settings.Refinement.GetValueOrDefault(), state.Contexts, cancellationToken);
        try
        {
            return TextArithmetic.DrawInstance(refined, settings, point, state.Output, cancellationToken);
        }
        finally
        {
            refined.Release();
        }
    }

    /// <summary>The location and total instance count at the end of a Huffman text strip.</summary>
    /// <param name="Across">The secondary coordinate of the strip.</param>
    /// <param name="First">The first symbol's primary coordinate.</param>
    /// <param name="Count">The total number of symbols drawn.</param>
    private readonly record struct StripCursor(int Across, int First, int Count);

    /// <summary>The per-region symbols, refinement contexts and destination.</summary>
    /// <param name="symbols">The available symbols.</param>
    /// <param name="contexts">The refinement states shared across all of the region's arithmetic blocks.</param>
    /// <param name="output">The target bitmap.</param>
    /// <param name="counts">The counts of assigned prefixes by length.</param>
    /// <param name="identifiers">The symbol identifiers in canonical prefix order.</param>
    /// <param name="identifierBits">The fixed identifier width, or zero for canonical identifiers.</param>
    private readonly ref struct HuffmanTextState(
        ReadOnlySpan<SymbolBitmap> symbols,
        Span<byte> contexts,
        Span<byte> output,
        ReadOnlySpan<int> counts,
        ReadOnlySpan<int> identifiers,
        int identifierBits)
    {
        /// <summary>Gets the imported symbol bitmaps.</summary>
        internal ReadOnlySpan<SymbolBitmap> Symbols { get; } = symbols;

        /// <summary>Gets the shared probability states.</summary>
        internal Span<byte> Contexts { get; } = contexts;

        /// <summary>Gets the packed destination.</summary>
        internal Span<byte> Output { get; } = output;

        /// <summary>Gets the counts of assigned prefixes by length.</summary>
        internal ReadOnlySpan<int> Counts { get; } = counts;

        /// <summary>Gets the identifiers in canonical prefix order.</summary>
        internal ReadOnlySpan<int> Identifiers { get; } = identifiers;

        /// <summary>Gets the fixed identifier width for a dictionary aggregate.</summary>
        internal int IdentifierBits { get; } = identifierBits;
    }
}
