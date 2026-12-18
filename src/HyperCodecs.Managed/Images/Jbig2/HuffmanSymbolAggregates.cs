// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes refined and composite symbols in a Huffman dictionary under T.88 section 6.5.8.2.</summary>
internal static class HuffmanSymbolAggregates
{
    /// <summary>Decodes all new height classes with shared refinement statistics.</summary>
    /// <param name="reader">The Huffman stream at the first height class.</param>
    /// <param name="header">The dictionary bounds and refinement template.</param>
    /// <param name="tables">The numeric field tables.</param>
    /// <param name="symbols">The symbols available so far, extended as symbols are decoded.</param>
    /// <param name="storage">The page's symbol rental owner.</param>
    /// <param name="contexts">The mutable refinement statistics, or empty to start with local zeroed statistics.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void Decode(
        scoped ref MostSignificantBitReader reader,
        in DictionaryHeader header,
        in HuffmanDictionaryTables tables,
        scoped ref DictionaryScratch<SymbolBitmap> symbols,
        scoped ref SymbolStorage storage,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        if (symbols.Count == header.Total)
        {
            return;
        }

        var refinement = header.Refinement.GetValueOrDefault();
        if (contexts.IsEmpty)
        {
            contexts = refinement.CompactTemplate
                ? stackalloc byte[RefinementBitmaps.CompactContextCount]
                : stackalloc byte[RefinementBitmaps.ContextCount];
            contexts.Clear();
        }

        var height = 0;

        // Section 6.5.8.2.3 sizes identifiers for the whole dictionary, not the current symbol list.
        var identifierBits = BitOperations.Log2((uint)(header.Total - 1)) + 1;
        while (symbols.Count < header.Total)
        {
            cancellationToken.ThrowIfCancellationRequested();
            height = TextArithmetic.ValidateCoordinate((long)height + tables.Height.ReadRequired(ref reader));
            DecodeClass(ref reader, new(height, header.Total, identifierBits, refinement), tables, contexts, ref symbols, ref storage, cancellationToken);
        }
    }

    /// <summary>Decodes one height class until the width table's out-of-band marker.</summary>
    /// <param name="reader">The Huffman stream at the first width delta.</param>
    /// <param name="settings">The height, identifier width and refinement template.</param>
    /// <param name="tables">The width and instance count tables.</param>
    /// <param name="contexts">The dictionary's shared refinement contexts.</param>
    /// <param name="symbols">The available symbols, extended with newly decoded ones.</param>
    /// <param name="storage">The page's symbol rental owner.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The height class is empty, exceeds the symbol count or contains an empty aggregate.</exception>
    private static void DecodeClass(
        scoped ref MostSignificantBitReader reader,
        HeightClass settings,
        in HuffmanDictionaryTables tables,
        scoped Span<byte> contexts,
        scoped ref DictionaryScratch<SymbolBitmap> symbols,
        scoped ref SymbolStorage storage,
        CancellationToken cancellationToken)
    {
        var initialCount = symbols.Count;
        var width = 0;
        while (tables.Width.Read(ref reader) is { } delta)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (symbols.Count == settings.Total)
            {
                throw new InvalidDataException("The JBIG2 Huffman height class exceeds the declared symbol count.");
            }

            width = TextArithmetic.ValidateCoordinate((long)width + delta);
            var size = new ImageSize(width, settings.Height);
            var instances = tables.Instances.ReadRequired(ref reader);
            if (instances <= 0)
            {
                throw new InvalidDataException("The JBIG2 Huffman symbol aggregate is empty.");
            }

            var symbol = instances == 1
                ? DecodeSingle(ref reader, size, settings, symbols.Values, contexts, cancellationToken)
                : DecodeComposition(ref reader, TextSettings.ForAggregate(size, instances, settings.Refinement), settings.IdentifierBits, symbols.Values, contexts, cancellationToken);
            storage.Own(symbol);
            symbols.Add(symbol);
        }

        if (symbols.Count == initialCount)
        {
            throw new InvalidDataException("The JBIG2 Huffman height class is empty.");
        }
    }

    /// <summary>Decodes the single-symbol arithmetic refinement in T.88 Table 18.</summary>
    /// <param name="reader">The Huffman stream at the symbol identifier.</param>
    /// <param name="size">The refined symbol dimensions.</param>
    /// <param name="settings">The identifier width and refinement template.</param>
    /// <param name="symbols">The symbols available so far.</param>
    /// <param name="contexts">The shared refinement contexts.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The refined symbol and its rental.</returns>
    private static SymbolBitmap DecodeSingle(
        scoped ref MostSignificantBitReader reader,
        ImageSize size,
        HeightClass settings,
        scoped ReadOnlySpan<SymbolBitmap> symbols,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        var original = HuffmanTextRegions.ReadFixedSymbol(ref reader, symbols, settings.IdentifierBits);
        var x = StandardHuffmanTables.TableB15.ReadRequired(ref reader);
        var y = StandardHuffmanTables.TableB15.ReadRequired(ref reader);
        return HuffmanTextRegions.DecodeRefinement(ref reader, StandardHuffmanTables.TableB1, original, new(size, original.Size, x, y), settings.Refinement, contexts, cancellationToken);
    }

    /// <summary>Composes multiple symbol instances into one dictionary bitmap.</summary>
    /// <param name="reader">The Huffman stream at the first strip coordinate.</param>
    /// <param name="settings">The aggregate text layout.</param>
    /// <param name="identifierBits">The dictionary-wide identifier width.</param>
    /// <param name="symbols">The symbols available so far.</param>
    /// <param name="contexts">The shared refinement contexts.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The composed symbol and its rental.</returns>
    private static SymbolBitmap DecodeComposition(
        scoped ref MostSignificantBitReader reader,
        in TextSettings settings,
        int identifierBits,
        scoped ReadOnlySpan<SymbolBitmap> symbols,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        var bitmap = SymbolBitmap.Rent(settings.Size);
        try
        {
            HuffmanTextRegions.DecodeAggregate(ref reader, settings, symbols, identifierBits, bitmap.Pixels, contexts, cancellationToken);
            return bitmap;
        }
        catch
        {
            bitmap.Release();
            throw;
        }
    }

    /// <summary>The fields shared by all aggregate symbols in the current height class.</summary>
    /// <param name="Height">The symbol height in pixels.</param>
    /// <param name="Total">The final number of imported and new symbols.</param>
    /// <param name="IdentifierBits">The dictionary-wide identifier width.</param>
    /// <param name="Refinement">The refinement template.</param>
    private readonly record struct HeightClass(int Height, int Total, int IdentifierBits, RefinementSettings Refinement);
}
