// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Chooses exact-size glyph representatives within a caller-supplied pixel difference.</summary>
internal static class LossyGlyphs
{
    /// <summary>Prefers frequently occurring shapes and compares each original directly to a retained representative.</summary>
    /// <param name="symbols">The exact glyphs found on the input pages.</param>
    /// <param name="bitmaps">The packed bitmap arena.</param>
    /// <param name="instances">Every exact glyph occurrence in the batch.</param>
    /// <param name="limit">The inclusive per-glyph pixel difference.</param>
    /// <param name="replacements">Receives compact IDs and differences in ink counts.</param>
    /// <param name="retained">Receives the representatives only if at least one original was merged.</param>
    /// <param name="cancellationToken">Cancels indexing, comparison or sorting.</param>
    internal static void Merge(
        scoped ReadOnlySpan<SharedSymbol> symbols,
        scoped ReadOnlySpan<byte> bitmaps,
        scoped ReadOnlySpan<SharedSymbolInstance> instances,
        int limit,
        scoped Span<GlyphReplacement> replacements,
        scoped ref DictionaryScratch<SharedSymbol> retained,
        CancellationToken cancellationToken)
    {
        if (symbols.Length <= 1)
        {
            return;
        }

        DictionaryScratch<GlyphRank> order = default;
        DictionaryScratch<int> densities = default;
        SymbolSegmentIndex<int> groups = default;
        try
        {
            Rank(instances, replacements, ref order, cancellationToken);
            foreach (var rank in order.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var symbol = symbols[rank.Identifier];
                var shape = new GlyphDensity(symbol.Size, GlyphDifferences.CountInk(bitmaps.Slice(symbol.Offset, symbol.Length), cancellationToken));
                var match = Find(bitmaps, symbol, shape, limit, ref groups, new(retained.Values, densities.Values), cancellationToken);
                replacements[rank.Identifier] = match >= 0
                    ? new(~match, densities.Values[match] - shape.Count)
                    : new(Keep(symbol, shape, limit, ref groups, ref retained, ref densities), 0);
            }

            if (retained.Count == symbols.Length)
            {
                retained.Clear();
            }
        }
        finally
        {
            groups.Release();
            densities.Release();
            order.Release();
        }
    }

    /// <summary>Maps every original glyph to its transmitted dictionary identifier.</summary>
    /// <param name="replacements">The compact representative IDs and change markers.</param>
    /// <param name="identifiers">The transmitted IDs in compact order; replaced with IDs in original order.</param>
    /// <param name="retainedCount">The number of representatives in the emitted dictionary.</param>
    /// <param name="cancellationToken">Cancels mapping.</param>
    internal static void Resolve(scoped ReadOnlySpan<GlyphReplacement> replacements, scoped Span<int> identifiers, int retainedCount, CancellationToken cancellationToken)
    {
        int[]? rental = null;
        try
        {
            Span<int> codes = retainedCount <= HuffmanSymbolCodes.StackSymbols
                ? stackalloc int[retainedCount]
                : (rental = ArrayPool<int>.Shared.Rent(retainedCount)).AsSpan(0, retainedCount);
            identifiers[..retainedCount].CopyTo(codes);
            for (var index = 0; index < identifiers.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var alias = replacements[index].Index;
                identifiers[index] = codes[alias < 0 ? ~alias : alias];
            }
        }
        finally
        {
            if (rental is not null)
            {
                ArrayPool<int>.Shared.Return(rental);
            }
        }
    }

    /// <summary>Compares a source glyph with the actual retained bitmaps, never through an alias.</summary>
    /// <param name="bitmaps">The exact packed bitmaps.</param>
    /// <param name="symbol">The original glyph.</param>
    /// <param name="shape">The original dimensions and ink count.</param>
    /// <param name="group">The bucket chain and its density range.</param>
    /// <param name="candidates">The retained symbols and densities.</param>
    /// <param name="best">The current best candidate and remaining search bound.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The best candidate after examining this group.</returns>
    internal static BestGlyph FindInGroup(
        scoped ReadOnlySpan<byte> bitmaps,
        SharedSymbol symbol,
        GlyphDensity shape,
        GlyphGroup group,
        scoped GlyphCandidates candidates,
        BestGlyph best,
        CancellationToken cancellationToken)
    {
        var pixels = bitmaps.Slice(symbol.Offset, symbol.Length);
        for (var identifier = group.Head; identifier >= 0 && best.Limit > 0; identifier = candidates.Symbols[identifier].Previous)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ref readonly var candidate = ref candidates.Symbols[identifier];
            var density = candidates.Densities[identifier];

            // A hash collision can chain glyphs of another size or density range into this group.
            if (candidate.Size != shape.Size || density < group.MinimumInk || density > group.MaximumInk || Math.Abs(shape.Count - density) > best.Limit)
            {
                continue;
            }

            var distance = GlyphDifferences.Count(pixels, bitmaps.Slice(candidate.Offset, candidate.Length), best.Limit, cancellationToken);
            if (distance <= best.Limit)
            {
                // Exact duplicates were removed before this stage. A distance of one cannot be improved.
                best = new(identifier, distance - 1);
            }
        }

        return best;
    }

    /// <summary>Ranks originals by occurrence count, breaking ties in discovery order.</summary>
    /// <param name="instances">The occurrences to count.</param>
    /// <param name="counts">Temporary per-symbol counts.</param>
    /// <param name="order">The symbols and counts sorted in preference order.</param>
    /// <param name="cancellationToken">Cancels counting.</param>
    private static void Rank(
        scoped ReadOnlySpan<SharedSymbolInstance> instances,
        scoped Span<GlyphReplacement> counts,
        scoped ref DictionaryScratch<GlyphRank> order,
        CancellationToken cancellationToken)
    {
        counts.Clear();
        foreach (var instance in instances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ref var entry = ref counts[instance.Identifier];
            entry = new(entry.Index + 1, 0);
        }

        for (var index = 0; index < counts.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            order.Add(new(index, counts[index].Index));
        }

        order.Written.Sort(Compare);
    }

    /// <summary>Compares two originals in descending frequency and ascending discovery order.</summary>
    /// <param name="left">The first original.</param>
    /// <param name="right">The second original.</param>
    /// <returns>The relative preference.</returns>
    private static int Compare(GlyphRank left, GlyphRank right)
    {
        var counts = right.Count.CompareTo(left.Count);
        return counts != 0 ? counts : left.Identifier.CompareTo(right.Identifier);
    }

    /// <summary>Adds an unmatched original to the group of compatible dimensions and ink densities.</summary>
    /// <param name="symbol">The original bitmap reference.</param>
    /// <param name="shape">Its dimensions and black sample count.</param>
    /// <param name="limit">The maximum difference, which determines bucket width.</param>
    /// <param name="groups">The representatives indexed by dimensions and density bucket.</param>
    /// <param name="retained">The retained bitmap references and group links.</param>
    /// <param name="densities">The corresponding exact ink counts.</param>
    /// <returns>The new compact identifier.</returns>
    private static int Keep(
        SharedSymbol symbol,
        GlyphDensity shape,
        int limit,
        scoped ref SymbolSegmentIndex<int> groups,
        scoped ref DictionaryScratch<SharedSymbol> retained,
        scoped ref DictionaryScratch<int> densities)
    {
        var identifier = retained.Count;
        var key = Key(shape.Size, Bucket(shape.Count, limit));
        if (groups.TryGetValue(key, out var first))
        {
            var head = retained.Values[first];
            retained.Add(symbol with { Previous = head.Previous });
            retained.Written[first] = head with { Previous = identifier };
        }
        else
        {
            retained.Add(symbol with { Previous = -1 });
            _ = groups.TryAdd(key, identifier);
        }

        densities.Add(shape.Count);
        return identifier;
    }

    /// <summary>Finds the nearest kept glyph among the only density buckets that could match.</summary>
    /// <param name="bitmaps">The shared packed bitmap storage.</param>
    /// <param name="symbol">The original glyph.</param>
    /// <param name="shape">The original dimensions and ink count.</param>
    /// <param name="limit">The maximum distance.</param>
    /// <param name="groups">The indexed representative heads.</param>
    /// <param name="candidates">The retained references and exact ink counts.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The closest compact ID or -1 if none qualifies.</returns>
    private static int Find(
        scoped ReadOnlySpan<byte> bitmaps,
        SharedSymbol symbol,
        GlyphDensity shape,
        int limit,
        scoped ref SymbolSegmentIndex<int> groups,
        scoped GlyphCandidates candidates,
        CancellationToken cancellationToken)
    {
        var first = Bucket(Math.Max(0, shape.Count - limit), limit);
        var last = Bucket((long)shape.Count + limit, limit);
        var best = new BestGlyph(-1, limit);
        for (var bucket = first; bucket <= last && best.Limit > 0; bucket++)
        {
            if (!groups.TryGetValue(Key(shape.Size, bucket), out var head))
            {
                continue;
            }

            var minimumInk = bucket * (limit + 1L);
            best = FindInGroup(bitmaps, symbol, shape, new(head, minimumInk, minimumInk + limit), candidates, best, cancellationToken);
        }

        return best.Identifier;
    }

    /// <summary>Groups nearby ink counts without excluding anything within the difference bound.</summary>
    /// <param name="count">The number of black samples or a search limit.</param>
    /// <param name="limit">The maximum accepted distance.</param>
    /// <returns>The density bucket.</returns>
    private static int Bucket(long count, int limit) => (int)(count / (limit + 1L));

    /// <summary>Hashes a dimension and bucket pair for the representative index.</summary>
    /// <param name="size">The exact dimensions.</param>
    /// <param name="bucket">The density bucket.</param>
    /// <returns>The dictionary key. Candidate checks disambiguate hash collisions.</returns>
    private static uint Key(ImageSize size, int bucket) => (uint)HashCode.Combine(size, bucket);

    /// <summary>The original dimensions and black sample count.</summary>
    /// <param name="Size">The trimmed dimensions.</param>
    /// <param name="Count">The number of black samples.</param>
    internal readonly record struct GlyphDensity(ImageSize Size, int Count);

    /// <summary>One compatible ink range and the start of its candidate chain.</summary>
    /// <param name="Head">The first candidate ID.</param>
    /// <param name="MinimumInk">The smallest ink count in this bucket.</param>
    /// <param name="MaximumInk">The largest ink count in this bucket.</param>
    internal readonly record struct GlyphGroup(int Head, long MinimumInk, long MaximumInk);

    /// <summary>The closest match so far and the largest strictly better distance.</summary>
    /// <param name="Identifier">The compact representative ID, or -1 when unmatched.</param>
    /// <param name="Limit">The greatest distance worth checking.</param>
    internal readonly record struct BestGlyph(int Identifier, int Limit);

    /// <summary>The retained symbols and cached ink counts used for compatibility checks.</summary>
    /// <param name="symbols">The exact references in compact order.</param>
    /// <param name="densities">The ink count of each retained symbol.</param>
    internal readonly ref struct GlyphCandidates(ReadOnlySpan<SharedSymbol> symbols, ReadOnlySpan<int> densities)
    {
        /// <summary>Gets the exact retained bitmaps.</summary>
        internal ReadOnlySpan<SharedSymbol> Symbols { get; } = symbols;

        /// <summary>Gets the black sample counts.</summary>
        internal ReadOnlySpan<int> Densities { get; } = densities;
    }

    /// <summary>One exact glyph's frequency and position in discovery order.</summary>
    /// <param name="Identifier">The original ID.</param>
    /// <param name="Count">The number of occurrences.</param>
    private readonly record struct GlyphRank(int Identifier, int Count);
}
