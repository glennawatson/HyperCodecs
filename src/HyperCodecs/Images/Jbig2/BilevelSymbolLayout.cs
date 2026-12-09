// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>The discovered symbols, mapped into the dictionary's transmitted order.</summary>
/// <param name="ends">The exclusive instance-end index for each input page.</param>
/// <param name="instances">The placed symbols in strip order.</param>
/// <param name="symbols">The symbol metadata in discovery order.</param>
/// <param name="identifiers">The transmitted ID for each discovered symbol.</param>
/// <param name="replacements">The glyph substitutions and ink differences, empty for exact encoding.</param>
/// <param name="retained">The representatives in compact order.</param>
/// <param name="bitmaps">The packed storage backing the retained references.</param>
internal readonly ref struct BilevelSymbolLayout(
    ReadOnlySpan<int> ends,
    ReadOnlySpan<SharedSymbolInstance> instances,
    ReadOnlySpan<SharedSymbol> symbols,
    ReadOnlySpan<int> identifiers,
    ReadOnlySpan<GlyphReplacement> replacements,
    ReadOnlySpan<SharedSymbol> retained,
    ReadOnlySpan<byte> bitmaps)
{
    /// <summary>The exclusive instance-end index for each page.</summary>
    private readonly ReadOnlySpan<int> _ends = ends;

    /// <summary>The shared instances in batch order.</summary>
    private readonly ReadOnlySpan<SharedSymbolInstance> _instances = instances;

    /// <summary>The compact IDs, with a complemented value marking a changed bitmap.</summary>
    private readonly ReadOnlySpan<GlyphReplacement> _replacements = replacements;

    /// <summary>The references in compact dictionary order.</summary>
    private readonly ReadOnlySpan<SharedSymbol> _retained = retained;

    /// <summary>The arena storing the glyph bitmaps.</summary>
    private readonly ReadOnlySpan<byte> _bitmaps = bitmaps;

    /// <summary>Gets the source glyph metadata.</summary>
    internal ReadOnlySpan<SharedSymbol> Symbols { get; } = symbols;

    /// <summary>Gets the mapping from discovered IDs to transmitted IDs.</summary>
    internal ReadOnlySpan<int> Identifiers { get; } = identifiers;

    /// <summary>Gets the number of entries referenced by the text regions.</summary>
    internal int DictionaryCount => _retained.Length;

    /// <summary>Gets or initializes whether substitutions preserve the original glyph.</summary>
    internal bool RefineSubstitutions { get; init; }

    /// <summary>Creates the text layout after a refinement dictionary has exported every exact glyph.</summary>
    /// <returns>The same placements with exact IDs and no per-instance substitutions.</returns>
    internal BilevelSymbolLayout UseExactDictionary() => new(_ends, _instances, Symbols, Identifiers, [], Symbols, _bitmaps);

    /// <summary>Gets the instances for a single page in strip order.</summary>
    /// <param name="index">The zero-based page index.</param>
    /// <returns>The symbol instances on the page.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<SharedSymbolInstance> PageInstances(int index) => _instances[(index == 0 ? 0 : _ends[index - 1]).._ends[index]];

    /// <summary>Gets the chosen drawable bitmap of a glyph on a page with substitutions.</summary>
    /// <param name="identifier">The glyph's original ID.</param>
    /// <returns>The packed representative.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> GetRepresentative(int identifier)
    {
        var alias = _replacements[identifier].Index;
        var reference = _retained[alias < 0 ? ~alias : alias];
        return _bitmaps.Slice(reference.Offset, reference.Length);
    }

    /// <summary>Gets the original packed glyph bitmap for a substitution that needs refinement.</summary>
    /// <param name="identifier">The glyph's original ID.</param>
    /// <returns>The original bitmap, or an empty span when the representative is already exact.</returns>
    internal ReadOnlySpan<byte> GetRefinement(int identifier)
    {
        if (_replacements[identifier].Index >= 0)
        {
            return [];
        }

        var symbol = Symbols[identifier];
        return _bitmaps.Slice(symbol.Offset, symbol.Length);
    }

    /// <summary>Checks whether a text region needs to signal refinement indicators.</summary>
    /// <param name="instances">The glyph placements in the region.</param>
    /// <param name="cancellationToken">Cancels scanning the placements.</param>
    /// <returns>Whether any transmitted representative differs from its exact glyph.</returns>
    internal bool HasRefinements(ReadOnlySpan<SharedSymbolInstance> instances, CancellationToken cancellationToken)
    {
        if (!RefineSubstitutions || _retained.Length == Symbols.Length)
        {
            return false;
        }

        foreach (var instance in instances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_replacements[instance.Identifier].Index < 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Counts the net change in ink before the representative bitmaps are combined.</summary>
    /// <param name="index">The zero-based page index.</param>
    /// <param name="cancellationToken">Cancels scanning a large page.</param>
    /// <returns>Whether any glyph is substituted and the net change in its component ink.</returns>
    internal BilevelSymbolLayoutPageVariation GetVariation(int index, CancellationToken cancellationToken)
    {
        if (RefineSubstitutions || _replacements.IsEmpty)
        {
            return default;
        }

        var substituted = false;
        long ink = 0;
        foreach (var instance in PageInstances(index))
        {
            cancellationToken.ThrowIfCancellationRequested();
            ref readonly var change = ref _replacements[instance.Identifier];
            substituted |= change.Index < 0;
            ink += change.InkDelta;
        }

        return new(substituted, ink);
    }
}
