// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Indexes dictionary and table segments and owns decoded bitmaps for one page operation.</summary>
internal ref struct SymbolStorage
{
    /// <summary>The number of dependencies tracked inline before using a separate number index.</summary>
    private const int InlineDependencies = 8;

    /// <summary>The available segment descriptors, including unreferenced dictionaries.</summary>
    private SymbolSegmentIndex<Definition> _definitions;

    /// <summary>The symbol exports and retained bitmap contexts for decoded dictionaries.</summary>
    private SymbolSegmentIndex<DecodedDictionary> _exports;

    /// <summary>The unique rentals, which may appear in more than one export list.</summary>
    private DictionaryScratch<SymbolBitmap> _owned;

    /// <summary>The combined inputs for the current text region when it references multiple dictionaries.</summary>
    private DictionaryScratch<SymbolBitmap> _combined;

    /// <summary>Custom tables already decoded during this page operation.</summary>
    private SymbolSegmentIndex<HuffmanTable> _tables;

    /// <summary>The first pattern dictionary used, stored inline for single-dictionary pages.</summary>
    private PatternEntry? _firstPattern;

    /// <summary>Pattern dictionaries used by the page's halftone segments.</summary>
    private Dictionary<uint, PatternDictionary>? _patterns;

    /// <summary>Registers a dictionary or coded table without decoding unused declarations.</summary>
    /// <param name="segment">The dictionary or coded table descriptor.</param>
    /// <param name="globalStream">Whether it was read from the separate global stream.</param>
    /// <exception cref="InvalidDataException">The segment number is duplicated.</exception>
    internal void Register(in Jbig2Segment segment, bool globalStream)
    {
        if (!_definitions.TryAdd(segment.Number, new(segment, globalStream)))
        {
            throw new InvalidDataException("The JBIG2 stream contains duplicate dictionary or coded table numbers.");
        }
    }

    /// <summary>Takes ownership of a newly decoded symbol.</summary>
    /// <param name="symbol">The rented symbol bitmap.</param>
    internal void Own(SymbolBitmap symbol)
    {
        try
        {
            _owned.Add(symbol);
        }
        catch
        {
            symbol.Release();
            throw;
        }
    }

    /// <summary>Decodes the referred-to dictionaries and concatenates their exports in reference order.</summary>
    /// <param name="referent">The segment that refers to the dictionaries.</param>
    /// <param name="sources">The page and global streams containing the registered segments.</param>
    /// <param name="cancellationToken">Cancels dictionary decoding.</param>
    /// <returns>The available symbols in ID order.</returns>
    internal ReadOnlySpan<SymbolBitmap> Collect(in Jbig2Segment referent, Jbig2Sources sources, CancellationToken cancellationToken)
    {
        SymbolExports first = default;
        _combined.Clear();
        for (var index = 0; index < referent.ReferenceCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dictionary = GetSymbolDefinition(referent, sources.Page, index);
            if (dictionary.Segment.Type == SegmentPayloads.CodedTable)
            {
                continue;
            }

            var exports = GetDecoded(dictionary, sources, cancellationToken);
            if (first.Count == 0)
            {
                first = exports;
            }
            else if (exports.Count != 0)
            {
                if (_combined.Count == 0)
                {
                    _combined.AddRange(first.Symbols);
                }

                _combined.AddRange(exports.Symbols);
            }
        }

        return _combined.Count == 0 ? first.Symbols : _combined.Values;
    }

    /// <summary>Returns the referred-to custom Huffman tables in their original reference order.</summary>
    /// <param name="referent">The dictionary or text segment selecting custom tables.</param>
    /// <param name="sources">The page and global streams containing the registered segments.</param>
    /// <param name="tables">Space for the selected table references.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The number of selected custom tables.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int CollectTables(in Jbig2Segment referent, Jbig2Sources sources, scoped Span<HuffmanTable> tables, CancellationToken cancellationToken) =>
        CollectTables(referent, sources.Page, sources, tables, cancellationToken);

    /// <summary>Gets the sole pattern dictionary referred to by a halftone segment (T.88 §7.3.4).</summary>
    /// <param name="referent">The halftone segment selecting a pattern dictionary.</param>
    /// <param name="sources">The page and global streams containing the references.</param>
    /// <param name="token">Cancels dictionary decoding.</param>
    /// <returns>The decoded, page-owned dictionary.</returns>
    /// <exception cref="InvalidDataException">The reference count or target type is incorrect.</exception>
    internal PatternDictionary GetPattern(in Jbig2Segment referent, Jbig2Sources sources, CancellationToken token)
    {
        if (referent.ReferenceCount != 1)
        {
            throw new InvalidDataException("A JBIG2 halftone segment must refer to one pattern dictionary.");
        }

        var (segment, global) = GetDefinition(referent, sources.Page, 0);
        if (segment.Type != SegmentPayloads.PatternDictionary || segment.ReferenceCount != 0)
        {
            throw new InvalidDataException("The JBIG2 halftone reference is not a valid pattern dictionary.");
        }

        var number = segment.Number;
        if (_firstPattern is { } first && first.Number == number)
        {
            return first.Dictionary;
        }

        if (_patterns is not null && _patterns.TryGetValue(number, out var dictionary))
        {
            return dictionary;
        }

        var data = sources.Select(global).Slice(segment.DataOffset, segment.DataLength);
        dictionary = PatternDictionaries.Decode(data, token);
        if (_firstPattern is null)
        {
            _firstPattern = new(number, dictionary);
            return dictionary;
        }

        try
        {
            (_patterns ??= []).Add(number, dictionary);
            return dictionary;
        }
        catch
        {
            dictionary.Release();
            throw;
        }
    }

    /// <summary>Returns every unique bitmap once, including re-exported symbols and collective patterns.</summary>
    internal void Release()
    {
        _combined.Release();
        ReleaseTables();
        for (var index = 0; index < _exports.InlineCount; index++)
        {
            _exports.GetInlineValue(index).Release();
        }

        foreach (ref readonly var entry in _exports.Overflow)
        {
            if (entry.Occupied)
            {
                entry.Value.Release();
            }
        }

        _exports.Release();
        _definitions.Release();
        foreach (var symbol in _owned.Values)
        {
            symbol.Release();
        }

        _owned.Release();
        _firstPattern?.Dictionary.Release();
        if (_patterns is not null)
        {
            foreach (var (_, dictionary) in _patterns)
            {
                dictionary.Release();
            }
        }

        this = default;
    }

    /// <summary>Tracks unique dependencies without allocating for a small graph.</summary>
    /// <param name="number">The segment number of a discovered dependency.</param>
    /// <param name="pending">The dependencies found so far.</param>
    /// <param name="visited">The number index for a larger dependency graph.</param>
    /// <returns>Whether this is the first visit to this dependency.</returns>
    private static bool Visit(uint number, scoped ReadOnlySpan<Definition> pending, scoped ref SymbolSegmentIndex<byte> visited)
    {
        if (visited.InlineCount != 0)
        {
            return visited.TryAdd(number, 0);
        }

        foreach (ref readonly var definition in pending)
        {
            if (definition.Segment.Number == number)
            {
                return false;
            }
        }

        if (pending.Length == InlineDependencies)
        {
            foreach (ref readonly var definition in pending)
            {
                _ = visited.TryAdd(definition.Segment.Number, 0);
            }

            _ = visited.TryAdd(number, 0);
        }

        return true;
    }

    /// <summary>Returns the rentals of the custom canonical tables used by this page.</summary>
    private void ReleaseTables()
    {
        for (var index = 0; index < _tables.InlineCount; index++)
        {
            _tables.GetInlineValue(index).Release();
        }

        foreach (ref readonly var entry in _tables.Overflow)
        {
            if (entry.Occupied)
            {
                entry.Value.Release();
            }
        }

        _tables.Release();
    }

    /// <summary>Returns the referred-to custom Huffman tables in their original reference order.</summary>
    /// <param name="referent">The dictionary or text segment selecting custom tables.</param>
    /// <param name="source">The stream from which the referring segment was read.</param>
    /// <param name="sources">The page and global streams containing the registered segments.</param>
    /// <param name="tables">Space for the selected table references.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The number of selected custom tables.</returns>
    /// <exception cref="InvalidDataException">The segment refers to more tables than the format permits.</exception>
    private int CollectTables(in Jbig2Segment referent, ReadOnlySpan<byte> source, Jbig2Sources sources, scoped Span<HuffmanTable> tables, CancellationToken cancellationToken)
    {
        var count = 0;
        for (var index = 0; index < referent.ReferenceCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var descriptor = GetSymbolDefinition(referent, source, index);
            if (descriptor.Segment.Type != SegmentPayloads.CodedTable)
            {
                continue;
            }

            if (count == tables.Length)
            {
                throw new InvalidDataException("The JBIG2 segment refers to too many coded Huffman tables.");
            }

            tables[count] = GetTable(descriptor.Segment, sources.Select(descriptor.GlobalStream), cancellationToken);
            count++;
        }

        return count;
    }

    /// <summary>Decodes a table once, even when several regions refer to it.</summary>
    /// <param name="segment">The coded table descriptor.</param>
    /// <param name="source">The containing bytes.</param>
    /// <param name="cancellationToken">Cancels table decoding.</param>
    /// <returns>The requested custom table.</returns>
    /// <exception cref="InvalidDataException">The table number was already registered with decoded data.</exception>
    private HuffmanTable GetTable(in Jbig2Segment segment, ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (_tables.TryGetValue(segment.Number, out var table))
        {
            return table;
        }

        table = CodedHuffmanTables.Rent(source.Slice(segment.DataOffset, segment.DataLength), cancellationToken);
        try
        {
            if (!_tables.TryAdd(segment.Number, table))
            {
                throw new InvalidDataException("The JBIG2 Huffman table was already decoded.");
            }

            return table;
        }
        catch
        {
            table.Release();
            throw;
        }
    }

    /// <summary>Finds a lower-numbered dictionary or table in the same page or in the global stream.</summary>
    /// <param name="referent">The referring segment.</param>
    /// <param name="source">The containing source bytes.</param>
    /// <param name="index">The index in the referring segment's reference list.</param>
    /// <returns>The referred-to descriptor.</returns>
    /// <exception cref="InvalidDataException">The reference does not name an available dictionary or table.</exception>
    private readonly Definition GetDefinition(in Jbig2Segment referent, ReadOnlySpan<byte> source, int index)
    {
        var number = SegmentHeaders.GetReference(source, referent, index);
        var definition = FindDefinition(number);
        if (definition.Segment.Page != 0 && definition.Segment.Page != referent.Page)
        {
            throw new InvalidDataException("A JBIG2 dictionary or table reference does not identify an available segment.");
        }

        return definition;
    }

    /// <summary>Finds a registered definition by segment number.</summary>
    /// <param name="number">The referred-to segment number.</param>
    /// <returns>The matching definition.</returns>
    /// <exception cref="InvalidDataException">No matching definition has been registered.</exception>
    private readonly Definition FindDefinition(uint number) =>
        _definitions.TryGetValue(number, out var definition)
            ? definition
            : throw new InvalidDataException("A JBIG2 dictionary or table reference does not identify an available segment.");

    /// <summary>Checks that a text or symbol reference does not name a pattern dictionary.</summary>
    /// <param name="referent">The referring text region or symbol dictionary.</param>
    /// <param name="source">The stream containing its reference list.</param>
    /// <param name="index">The reference index.</param>
    /// <returns>The referenced symbols or Huffman table.</returns>
    /// <exception cref="InvalidDataException">The reference names a pattern dictionary.</exception>
    private readonly Definition GetSymbolDefinition(in Jbig2Segment referent, ReadOnlySpan<byte> source, int index)
    {
        var definition = GetDefinition(referent, source, index);
        return definition.Segment.Type == SegmentPayloads.PatternDictionary
            ? throw new InvalidDataException("A JBIG2 text or symbol reference cannot name a pattern dictionary.")
            : definition;
    }

    /// <summary>Decodes reachable dictionaries in increasing segment order, without recursive calls.</summary>
    /// <param name="dictionary">The requested dictionary.</param>
    /// <param name="sources">The page and global streams containing the registered segments.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The symbols exported by the requested dictionary.</returns>
    private SymbolExports GetDecoded(in Definition dictionary, Jbig2Sources sources, CancellationToken cancellationToken)
    {
        if (FindExports(dictionary.Segment.Number) is { } existing)
        {
            return existing;
        }

        DictionaryScratch<SymbolBitmap> imported = default;
        try
        {
            return dictionary.Segment.ReferenceCount == 0
                ? DecodeDictionary(dictionary, sources, ref imported, cancellationToken)
                : DecodeDependencies(dictionary, sources, ref imported, cancellationToken);
        }
        finally
        {
            imported.Release();
        }
    }

    /// <summary>Decodes unresolved dictionaries in segment-number order.</summary>
    /// <param name="dictionary">The requested dictionary.</param>
    /// <param name="sources">The page and global streams containing dictionary payloads.</param>
    /// <param name="imported">Reusable scratch for the imports of the next dictionary.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The exports of the requested dictionary.</returns>
    private SymbolExports DecodeDependencies(in Definition dictionary, Jbig2Sources sources, scoped ref DictionaryScratch<SymbolBitmap> imported, CancellationToken cancellationToken)
    {
        Span<Definition> inline = stackalloc Definition[InlineDependencies];
        scoped var pending = new DictionaryScratch<Definition>(inline);
        try
        {
            Discover(dictionary, sources, ref pending, cancellationToken);

            // The Comparison overload does not wrap the default comparer in a delegate on each call.
            pending.Written.Sort(static (left, right) => left.Segment.Number.CompareTo(right.Segment.Number));
            var decoded = default(SymbolExports);
            foreach (ref readonly var definition in pending.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (segment, globalStream) = definition;
                imported.Clear();
                CollectDecoded(segment, sources.Select(globalStream), ref imported, cancellationToken);
                decoded = DecodeDictionary(definition, sources, ref imported, cancellationToken);
            }

            return decoded;
        }
        finally
        {
            pending.Release();
        }
    }

    /// <summary>Decodes a dictionary after its referenced symbols have been resolved.</summary>
    /// <param name="definition">The code and stream location of the requested dictionary.</param>
    /// <param name="sources">The containing page and global streams.</param>
    /// <param name="imported">The available symbols in reference order.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded exports.</returns>
    /// <exception cref="InvalidDataException">The dictionary has already been decoded.</exception>
    private SymbolExports DecodeDictionary(in Definition definition, Jbig2Sources sources, scoped ref DictionaryScratch<SymbolBitmap> imported, CancellationToken cancellationToken)
    {
        var segment = definition.Segment;
        var data = sources.Select(definition.GlobalStream).Slice(segment.DataOffset, segment.DataLength);
        var header = DictionaryHeader.Read(data, imported.Count);
        var decoded = header.TransfersContexts
            ? DecodeWithContexts(definition, sources, data, header, ref imported, cancellationToken)
            : new(DecodeSymbols(definition, sources, data, header, ref imported, [], cancellationToken), null);
        try
        {
            if (!_exports.TryAdd(segment.Number, decoded))
            {
                throw new InvalidDataException("The JBIG2 dictionary was already decoded.");
            }
        }
        catch
        {
            decoded.Release();
            throw;
        }

        return decoded.Symbols;
    }

    /// <summary>Loads and saves bitmap statistics independently of the arithmetic integer contexts.</summary>
    /// <param name="definition">The descriptor of the dictionary requesting the contexts.</param>
    /// <param name="sources">The page and global streams.</param>
    /// <param name="data">The dictionary payload.</param>
    /// <param name="header">The validated dictionary header.</param>
    /// <param name="imported">The symbols imported from earlier dictionaries.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The exports and, if retained, the final bitmap statistics.</returns>
    private DecodedDictionary DecodeWithContexts(
        in Definition definition,
        Jbig2Sources sources,
        ReadOnlySpan<byte> data,
        in DictionaryHeader header,
        scoped ref DictionaryScratch<SymbolBitmap> imported,
        CancellationToken cancellationToken)
    {
        var layout = DictionaryContextLayout.Read(data, header);
        var seed = header.UsesContexts ? FindContextSource(definition, sources, layout, cancellationToken).Contexts : [];
        var rental = ArrayPool<byte>.Shared.Rent(layout.ContextCount);
        var transferred = false;
        try
        {
            var contexts = rental.AsSpan(0, layout.ContextCount);
            if (seed.IsEmpty)
            {
                contexts.Clear();
            }
            else
            {
                // Other dictionaries may still need the exact probabilities saved by the source.
                seed.CopyTo(contexts);
            }

            var symbols = DecodeSymbols(definition, sources, data, header, ref imported, contexts, cancellationToken);
            if (!header.RetainsContexts)
            {
                return new(symbols, null);
            }

            transferred = true;
            return new(symbols, new DictionaryContextSnapshot(layout, rental));
        }
        finally
        {
            if (!transferred)
            {
                ArrayPool<byte>.Shared.Return(rental);
            }
        }
    }

    /// <summary>Resolves the retained contexts of the last symbol dictionary in reference order.</summary>
    /// <param name="definition">The dictionary requesting the contexts.</param>
    /// <param name="sources">The page and global streams with the references.</param>
    /// <param name="layout">The coding mode and adaptive template that must match.</param>
    /// <param name="cancellationToken">Cancels the reference scan.</param>
    /// <returns>The compatible, read-only bitmap statistics.</returns>
    /// <exception cref="InvalidDataException">The last dictionary did not retain compatible bitmap contexts.</exception>
    private readonly DictionaryContextSnapshot FindContextSource(
        in Definition definition,
        Jbig2Sources sources,
        in DictionaryContextLayout layout,
        CancellationToken cancellationToken)
    {
        var segment = definition.Segment;
        var source = sources.Select(definition.GlobalStream);
        for (var index = segment.ReferenceCount - 1; index >= 0; index--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var referenced = GetSymbolDefinition(segment, source, index).Segment;
            if (referenced.Type == SegmentPayloads.CodedTable)
            {
                continue;
            }

            if (_exports.TryGetValue(referenced.Number, out var decoded) && decoded.Contexts is { } saved && saved.Layout == layout)
            {
                return saved;
            }

            break;
        }

        throw new InvalidDataException("The last referenced JBIG2 symbol dictionary did not retain compatible bitmap contexts.");
    }

    /// <summary>Decodes symbols using the coding mode announced in the checked header.</summary>
    /// <param name="definition">The dictionary's page or global descriptor.</param>
    /// <param name="sources">The page and global streams containing table references.</param>
    /// <param name="data">The complete dictionary payload.</param>
    /// <param name="header">The validated dictionary header.</param>
    /// <param name="imported">The input symbols.</param>
    /// <param name="contexts">The bitmap contexts, or empty to start with zeroed local statistics.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The symbols exported by the dictionary.</returns>
    private SymbolExports DecodeSymbols(
        in Definition definition,
        Jbig2Sources sources,
        ReadOnlySpan<byte> data,
        in DictionaryHeader header,
        scoped ref DictionaryScratch<SymbolBitmap> imported,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken) =>
        header.Huffman
            ? DecodeHuffman(definition, sources, data[header.DataOffset..], header, ref imported, contexts, cancellationToken)
            : SymbolDictionaries.Decode(data, header, ref imported, ref this, contexts, cancellationToken);

    /// <summary>Resolves custom Huffman tables and decodes a symbol dictionary.</summary>
    /// <param name="definition">The dictionary segment descriptor and its containing stream.</param>
    /// <param name="sources">The page and global payload streams.</param>
    /// <param name="data">The coded symbol data.</param>
    /// <param name="header">The validated dictionary header.</param>
    /// <param name="imported">The available symbols in reference order.</param>
    /// <param name="contexts">The bitmap contexts, or empty to start with zeroed local statistics.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The symbols exported by the dictionary.</returns>
    private SymbolExports DecodeHuffman(
        in Definition definition,
        Jbig2Sources sources,
        ReadOnlySpan<byte> data,
        in DictionaryHeader header,
        scoped ref DictionaryScratch<SymbolBitmap> imported,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        HuffmanTableReferences references = default;
        var tables = HuffmanTableReferences.AsSpan(ref references);
        var count = CollectTables(definition.Segment, sources.Select(definition.GlobalStream), sources, tables, cancellationToken);
        return HuffmanSymbolDictionaries.Decode(data, header, ref imported, tables[..count], ref this, contexts, cancellationToken);
    }

    /// <summary>Finds the exports of a dictionary already decoded for this page.</summary>
    /// <param name="number">The dictionary's segment number.</param>
    /// <returns>The export list, or null when the dictionary has not been decoded.</returns>
    private readonly SymbolExports? FindExports(uint number) => _exports.TryGetValue(number, out var decoded) ? decoded.Symbols : null;

    /// <summary>Finds the not-yet-decoded dictionaries required by a symbol dictionary.</summary>
    /// <param name="dictionary">The requested dictionary.</param>
    /// <param name="sources">The page and global streams containing the registered segments.</param>
    /// <param name="pending">The unresolved dependencies, including the requested dictionary.</param>
    /// <param name="cancellationToken">Cancels discovery.</param>
    private readonly void Discover(in Definition dictionary, scoped Jbig2Sources sources, scoped ref DictionaryScratch<Definition> pending, CancellationToken cancellationToken)
    {
        pending.Add(dictionary);
        SymbolSegmentIndex<byte> visited = default;
        try
        {
            for (var position = 0; position < pending.Count; position++)
            {
                var (segment, globalStream) = pending.Values[position];
                var source = sources.Select(globalStream);
                for (var index = 0; index < segment.ReferenceCount; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var reference = GetSymbolDefinition(segment, source, index);
                    var named = reference.Segment;
                    if (named.Type != SegmentPayloads.CodedTable && FindExports(named.Number) is null && Visit(named.Number, pending.Values, ref visited))
                    {
                        pending.Add(reference);
                    }
                }
            }
        }
        finally
        {
            visited.Release();
        }
    }

    /// <summary>Concatenates exports from dictionaries resolved earlier in segment order.</summary>
    /// <param name="segment">The segment that imports the symbols.</param>
    /// <param name="source">The containing source bytes.</param>
    /// <param name="imported">The destination for the imports in reference order.</param>
    /// <param name="cancellationToken">Cancels collection.</param>
    /// <exception cref="InvalidDataException">A named dictionary has no decoded export list.</exception>
    private void CollectDecoded(in Jbig2Segment segment, ReadOnlySpan<byte> source, scoped ref DictionaryScratch<SymbolBitmap> imported, CancellationToken cancellationToken)
    {
        for (var index = 0; index < segment.ReferenceCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reference = GetSymbolDefinition(segment, source, index).Segment;
            if (reference.Type == SegmentPayloads.CodedTable)
            {
                continue;
            }

            var symbols = FindExports(reference.Number) ?? throw new InvalidDataException("A referenced JBIG2 dictionary was not decoded.");
            imported.AddRange(symbols.Symbols);
        }
    }

    /// <summary>Identifies the stream that owns an indexed definition and its reference numbers.</summary>
    /// <param name="Segment">The encoded segment's descriptor.</param>
    /// <param name="GlobalStream">Whether its offsets point into the separate global stream.</param>
    private readonly record struct Definition(Jbig2Segment Segment, bool GlobalStream);

    /// <summary>A decoded dictionary's page-owned exports and saved probabilities.</summary>
    /// <param name="Symbols">The exported symbols in identifier order.</param>
    /// <param name="Contexts">The optional final bitmap statistics.</param>
    private readonly record struct DecodedDictionary(SymbolExports Symbols, DictionaryContextSnapshot? Contexts)
    {
        /// <summary>Returns the dictionary's owned rentals without returning any borrowed bitmaps.</summary>
        internal void Release()
        {
            Symbols.Release();
            Contexts?.Release();
        }
    }

    /// <summary>Identifies a decoded pattern dictionary by its segment number.</summary>
    /// <param name="Number">The dictionary's segment number.</param>
    /// <param name="Dictionary">The packed, page-owned patterns.</param>
    private readonly record struct PatternEntry(uint Number, PatternDictionary Dictionary);
}
