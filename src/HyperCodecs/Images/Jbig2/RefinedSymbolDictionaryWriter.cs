// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Writes a T.88 arithmetic symbol dictionary that refines symbols imported from a base dictionary.</summary>
internal static class RefinedSymbolDictionaryWriter
{
    /// <summary>Selects arithmetic refinement and the compact refinement template (T.88 §7.4.2.1.1).</summary>
    private const ushort CompactRefinement = 0x1002;

    /// <summary>The flags and template-zero coordinates that precede the symbol counts.</summary>
    private const int CountOffset = sizeof(ushort) + sizeof(ulong);

    /// <summary>Writes the refinements and updates their transmitted IDs after the imported symbols.</summary>
    /// <param name="layout">The original glyphs and the mappings to their base dictionary representatives.</param>
    /// <param name="identifiers">The mutable identifier mapping from the original glyph table.</param>
    /// <param name="payload">Receives the dictionary segment payload.</param>
    /// <param name="token">Cancels sorting, coding and writing.</param>
    internal static void Write(scoped BilevelSymbolLayout layout, scoped Span<int> identifiers, scoped ref FaxPayloadStorage payload, CancellationToken token)
    {
        DictionaryScratch<RefinedSymbol> order = default;
        try
        {
            for (var index = 0; index < layout.Symbols.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                if (!layout.GetRefinement(index).IsEmpty)
                {
                    order.Add(new(layout.Symbols[index].Size, index));
                }
            }

            order.Written.Sort(Compare);
            WriteHeader(identifiers.Length, order.Count, ref payload);
            Span<byte> staging = stackalloc byte[Jbig2HuffmanWriter.ScratchLength];
            scoped var encoder = new ArithmeticEncoder(ref payload, staging);
            WriteClasses(ref encoder, order.Values, layout, identifiers, token);
            encoder.Finish();
        }
        finally
        {
            order.Release();
        }
    }

    /// <summary>Orders definitions by height class, then width and original identifier.</summary>
    /// <param name="left">The first glyph.</param>
    /// <param name="right">The second glyph.</param>
    /// <returns>The relative order of the two definitions.</returns>
    private static int Compare(RefinedSymbol left, RefinedSymbol right)
    {
        var height = left.Size.Height.CompareTo(right.Size.Height);
        if (height != 0)
        {
            return height;
        }

        var width = left.Size.Width.CompareTo(right.Size.Width);
        return width != 0 ? width : left.Identifier.CompareTo(right.Identifier);
    }

    /// <summary>Writes the flags, generic adaptive coordinates and exported and new symbol counts.</summary>
    /// <param name="total">The imported symbols followed by refinements, all exported.</param>
    /// <param name="newCount">The number of refinements coded in this dictionary.</param>
    /// <param name="payload">Receives the complete dictionary header.</param>
    private static void WriteHeader(int total, int newCount, scoped ref FaxPayloadStorage payload)
    {
        const int HeaderLength = CountOffset + sizeof(ulong);
        var header = payload.GetSpan(HeaderLength);
        BinaryPrimitives.WriteUInt16BigEndian(header, CompactRefinement);
        GenericArithmeticRows.AdaptivePixels.CopyTo(header[sizeof(ushort)..]);
        BinaryPrimitives.WriteUInt32BigEndian(header[CountOffset..], (uint)total);
        BinaryPrimitives.WriteUInt32BigEndian(header[(CountOffset + sizeof(uint))..], (uint)newCount);
        payload.Advance(HeaderLength);
    }

    /// <summary>Writes the ordered height classes and an export run covering all available symbols.</summary>
    /// <param name="encoder">The aligned arithmetic encoder.</param>
    /// <param name="order">The refined definitions in transmission order.</param>
    /// <param name="layout">The imported and original glyph bitmaps.</param>
    /// <param name="symbolIdentifiers">The symbol identifiers before and after refining a bitmap.</param>
    /// <param name="token">Cancels refinement coding.</param>
    private static void WriteClasses(
        scoped ref ArithmeticEncoder encoder,
        scoped ReadOnlySpan<RefinedSymbol> order,
        scoped BilevelSymbolLayout layout,
        scoped Span<int> symbolIdentifiers,
        CancellationToken token)
    {
        Span<byte> integers = stackalloc byte[ArithmeticIntegers.StateCount];
        Span<byte> refinement = stackalloc byte[RefinementBitmaps.CompactContextCount];
        Span<byte> identifierStorage = stackalloc byte[ArithmeticSymbolIdentifiers.InlineCount];
        integers.Clear();
        refinement.Clear();
        using var identifiers = new ArithmeticSymbolIdentifiers(symbolIdentifiers.Length, identifierStorage);
        var height = 0;
        var width = 0;
        var next = layout.DictionaryCount;
        foreach (ref readonly var symbol in order)
        {
            token.ThrowIfCancellationRequested();
            if (symbol.Size.Height != height)
            {
                BeginHeight(ref encoder, integers, height, symbol.Size.Height);
                height = symbol.Size.Height;
                width = 0;
            }

            var identifier = symbol.Identifier;
            ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Width, symbol.Size.Width - width);
            ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Aggregate, 1);
            ArithmeticSymbolIdentifiers.Write(ref encoder, identifiers, symbolIdentifiers[identifier]);
            ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.RefinedX, 0);
            ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.RefinedY, 0);
            RefinementBitmaps.EncodeCompact(ref encoder, symbol.Size, layout.GetRefinement(identifier), layout.GetRepresentative(identifier), refinement, token);
            symbolIdentifiers[identifier] = next;
            next++;
            width = symbol.Size.Width;
        }

        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Width, null);
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Export, 0);
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Export, symbolIdentifiers.Length);
    }

    /// <summary>Closes any previous height class and codes the new height delta.</summary>
    /// <param name="encoder">The arithmetic encoder.</param>
    /// <param name="states">The probability states of the arithmetic integers.</param>
    /// <param name="previous">The previous height, or zero for the first class.</param>
    /// <param name="height">The new height.</param>
    private static void BeginHeight(scoped ref ArithmeticEncoder encoder, scoped Span<byte> states, int previous, int height)
    {
        if (previous != 0)
        {
            ArithmeticIntegers.Write(ref encoder, states, IntegerContext.Width, null);
        }

        ArithmeticIntegers.Write(ref encoder, states, IntegerContext.Height, height - previous);
    }

    /// <summary>A refined bitmap's height-class key and its original glyph identifier.</summary>
    /// <param name="Size">The exact bitmap dimensions.</param>
    /// <param name="Identifier">The glyph's discovery order identifier.</param>
    private readonly record struct RefinedSymbol(ImageSize Size, int Identifier);
}
