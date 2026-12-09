// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes Huffman symbol dictionaries with collective or aggregate bitmaps.</summary>
internal static class HuffmanSymbolDictionaries
{
    /// <summary>The width of the two-bit table selections.</summary>
    private const int SelectorMask = 0x03;

    /// <summary>The position of the height table selector.</summary>
    private const int HeightShift = 2;

    /// <summary>The position of the width table selector.</summary>
    private const int WidthShift = 4;

    /// <summary>The flag selecting a custom bitmap size table.</summary>
    private const ushort CustomBitmapSize = 0x0040;

    /// <summary>The flag selecting a custom aggregate instance count table.</summary>
    private const ushort CustomInstances = 0x0080;

    /// <summary>Reads new symbols and returns the dictionary's exports in identifier order.</summary>
    /// <param name="source">The coded symbol data.</param>
    /// <param name="header">The validated dictionary header.</param>
    /// <param name="symbols">The imported symbols, extended with decoded symbols.</param>
    /// <param name="customTables">The referenced custom tables in segment order.</param>
    /// <param name="storage">The page's symbol rental owner.</param>
    /// <param name="contexts">The mutable refinement statistics, or empty for local contexts.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The exported symbol bitmaps.</returns>
    internal static SymbolExports Decode(
        ReadOnlySpan<byte> source,
        in DictionaryHeader header,
        scoped ref DictionaryScratch<SymbolBitmap> symbols,
        scoped ReadOnlySpan<HuffmanTable> customTables,
        scoped ref SymbolStorage storage,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        var tables = SelectTables(header.Flags, customTables);
        if (header.Refinement.HasValue)
        {
            var reader = new MostSignificantBitReader(source);
            HuffmanSymbolAggregates.Decode(ref reader, header, tables, ref symbols, ref storage, contexts, cancellationToken);
            return ReadExports(ref reader, symbols.Values, header.Exports, cancellationToken);
        }

        return DecodeCollectives(source, header, tables, ref symbols, ref storage, cancellationToken);
    }

    /// <summary>Reads the collective bitmap of each non-refined height class in T.88 section 6.5.9.</summary>
    /// <param name="source">The Huffman stream at the first height class.</param>
    /// <param name="counts">The number of symbols after decoding and how many to export.</param>
    /// <param name="tables">The selected numeric field tables.</param>
    /// <param name="symbols">The imported and new symbols.</param>
    /// <param name="storage">The page's symbol rental owner.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The symbols selected for export.</returns>
    private static SymbolExports DecodeCollectives(
        ReadOnlySpan<byte> source,
        in DictionaryHeader counts,
        in HuffmanDictionaryTables tables,
        scoped ref DictionaryScratch<SymbolBitmap> symbols,
        scoped ref SymbolStorage storage,
        CancellationToken cancellationToken)
    {
        scoped var reader = new MostSignificantBitReader(source);
        const int InitialWidths = 32;
        Span<int> scratch = stackalloc int[InitialWidths];
        scoped var widths = new DictionaryScratch<int>(scratch);
        try
        {
            var height = 0;
            while (symbols.Count < counts.Total)
            {
                cancellationToken.ThrowIfCancellationRequested();
                height = TextArithmetic.ValidateCoordinate((long)height + tables.Height.ReadRequired(ref reader));
                var width = ReadWidths(ref reader, tables.Width, ref widths, counts.Total - symbols.Count, cancellationToken);
                var collective = ReadCollective(ref reader, new(width, height), tables.BitmapSize, cancellationToken);
                try
                {
                    ExtractSymbols(collective, widths.Values, ref symbols, ref storage, cancellationToken);
                }
                finally
                {
                    collective.Release();
                }
            }

            return ReadExports(ref reader, symbols.Values, counts.Exports, cancellationToken);
        }
        finally
        {
            widths.Release();
        }
    }

    /// <summary>Resolves the numeric field tables in the order required by T.88 section 7.4.2.1.6.</summary>
    /// <param name="flags">The dictionary flags containing the selectors.</param>
    /// <param name="customTables">The referenced custom tables.</param>
    /// <returns>The selected tables.</returns>
    private static HuffmanDictionaryTables SelectTables(ushort flags, ReadOnlySpan<HuffmanTable> customTables)
    {
        var select = new HuffmanTableSelection(customTables);
        var height = select.Select((flags >> HeightShift) & SelectorMask, StandardHuffmanTables.TableB4, StandardHuffmanTables.TableB5, null, false);
        var width = select.Select((flags >> WidthShift) & SelectorMask, StandardHuffmanTables.TableB2, StandardHuffmanTables.TableB3, null, true);
        var bitmapSelector = (flags & CustomBitmapSize) != 0 ? HuffmanTableSelection.Custom : 0;
        var size = select.Select(bitmapSelector, StandardHuffmanTables.TableB1, null, null, false);
        var instances = (flags & CustomInstances) == 0 ? StandardHuffmanTables.TableB1 : select.Select(HuffmanTableSelection.Custom, StandardHuffmanTables.TableB1, null, null, false);
        select.VerifyComplete();
        return new(height, width, size, instances);
    }

    /// <summary>Reads one nonempty height class and computes the collective bitmap width.</summary>
    /// <param name="reader">The Huffman stream.</param>
    /// <param name="table">The delta and end-of-class table.</param>
    /// <param name="widths">The reusable list of symbol widths.</param>
    /// <param name="remaining">The number of symbols still to define.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The total width of the collective bitmap.</returns>
    /// <exception cref="InvalidDataException">The class has no symbols, uses a nonpositive width or exceeds the declared count.</exception>
    private static int ReadWidths(
        scoped ref MostSignificantBitReader reader,
        in HuffmanTable table,
        scoped ref DictionaryScratch<int> widths,
        int remaining,
        CancellationToken cancellationToken)
    {
        widths.Clear();
        var width = 0;
        var total = 0;
        while (table.Read(ref reader) is { } delta)
        {
            cancellationToken.ThrowIfCancellationRequested();
            width = TextArithmetic.ValidateCoordinate((long)width + delta);
            if (width <= 0 || widths.Count == remaining)
            {
                throw new InvalidDataException("The JBIG2 Huffman height class has an invalid symbol width or count.");
            }

            widths.Add(width);
            total = TextArithmetic.ValidateCoordinate((long)total + width);
        }

        if (widths.Count == 0)
        {
            throw new InvalidDataException("The JBIG2 Huffman height class is empty.");
        }

        return total;
    }

    /// <summary>Reads an aligned uncompressed or doubly modified read collective bitmap.</summary>
    /// <param name="reader">The Huffman stream advanced past the bitmap.</param>
    /// <param name="size">The collective bitmap dimensions.</param>
    /// <param name="sizeTable">The encoded bitmap length table.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The rented collective bitmap.</returns>
    private static SymbolBitmap ReadCollective(
        scoped ref MostSignificantBitReader reader,
        ImageSize size,
        in HuffmanTable sizeTable,
        CancellationToken cancellationToken)
    {
        var length = sizeTable.ReadRequired(ref reader);
        _ = size.RedGreenBlueAlphaByteCount;
        var packedLength = BilevelBitmap.GetStride(size.Width) * size.Height;
        var data = reader.ReadByteBlock(length == 0 ? packedLength : length);
        var collective = SymbolBitmap.Rent(size);
        try
        {
            if (length == 0)
            {
                data.CopyTo(collective.Pixels);
            }
            else
            {
                _ = CcittFax.DecodeModifiedModifiedRead(data, collective.Pixels, size, requireEndOfBlock: false, cancellationToken);
            }

            return collective;
        }
        catch
        {
            collective.Release();
            throw;
        }
    }

    /// <summary>Splits the collective bitmap into the individual symbols in the height class.</summary>
    /// <param name="collective">The collective bitmap.</param>
    /// <param name="widths">The individual symbol widths.</param>
    /// <param name="symbols">The dictionary under construction.</param>
    /// <param name="storage">The page's symbol rental owner.</param>
    /// <param name="cancellationToken">Cancels copying.</param>
    private static void ExtractSymbols(
        in SymbolBitmap collective,
        scoped ReadOnlySpan<int> widths,
        scoped ref DictionaryScratch<SymbolBitmap> symbols,
        scoped ref SymbolStorage storage,
        CancellationToken cancellationToken)
    {
        var x = 0;
        foreach (var width in widths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var symbol = SymbolBitmap.Rent(new(width, collective.Size.Height));
            storage.Own(symbol);
            CopySymbol(collective, symbol, x, cancellationToken);
            symbols.Add(symbol);
            x += width;
        }
    }

    /// <summary>Copies a symbol whose first column may be unaligned in the collective bitmap.</summary>
    /// <param name="collective">The collective bitmap.</param>
    /// <param name="symbol">The destination symbol.</param>
    /// <param name="x">The first source column.</param>
    /// <param name="cancellationToken">Cancels copying.</param>
    private static void CopySymbol(in SymbolBitmap collective, in SymbolBitmap symbol, int x, CancellationToken cancellationToken)
    {
        var source = collective.Pixels;
        var output = symbol.Pixels;
        var sourceStride = BilevelBitmap.GetStride(collective.Size.Width);
        var destinationStride = BilevelBitmap.GetStride(symbol.Size.Width);
        for (var row = 0; row < symbol.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destination = output.Slice(row * destinationStride, destinationStride);
            destination.Clear();
            for (var column = 0; column < symbol.Size.Width; column++)
            {
                BilevelBitmap.Set(destination, column, BilevelBitmap.Get(source, sourceStride, x + column, row));
            }
        }
    }

    /// <summary>Reads alternating export runs using the standard bitmap size and integer table.</summary>
    /// <param name="reader">The Huffman stream.</param>
    /// <param name="symbols">All imported and new symbols.</param>
    /// <param name="count">The declared export count.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The symbols selected for export.</returns>
    /// <exception cref="InvalidDataException">The export runs are out of bounds or incomplete.</exception>
    private static SymbolExports ReadExports(
        scoped ref MostSignificantBitReader reader,
        scoped ReadOnlySpan<SymbolBitmap> symbols,
        int count,
        CancellationToken cancellationToken)
    {
        var exports = SymbolExports.Rent(count);
        try
        {
            ReadExportRuns(ref reader, symbols, exports.Symbols, cancellationToken);
            return exports;
        }
        catch
        {
            exports.Release();
            throw;
        }
    }

    /// <summary>Applies the Huffman export runs without materializing the flags.</summary>
    /// <param name="reader">The Huffman stream at the first export run.</param>
    /// <param name="symbols">The available symbols.</param>
    /// <param name="exports">The destination with the declared count.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <exception cref="InvalidDataException">The runs exceed their bounds or export the wrong number of symbols.</exception>
    private static void ReadExportRuns(
        scoped ref MostSignificantBitReader reader,
        scoped ReadOnlySpan<SymbolBitmap> symbols,
        scoped Span<SymbolBitmap> exports,
        CancellationToken cancellationToken)
    {
        var remaining = exports;
        var export = false;
        while (!symbols.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = StandardHuffmanTables.TableB1.ReadRequired(ref reader);
            if ((uint)length > (uint)symbols.Length || (export && length > remaining.Length))
            {
                throw new InvalidDataException("A JBIG2 Huffman export run exceeds its bounds.");
            }

            if (export)
            {
                symbols[..length].CopyTo(remaining);
                remaining = remaining[length..];
            }

            symbols = symbols[length..];
            export = !export;
        }

        if (!remaining.IsEmpty)
        {
            throw new InvalidDataException("The JBIG2 Huffman dictionary exports a different number of symbols than declared.");
        }
    }
}
