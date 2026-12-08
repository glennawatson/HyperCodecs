// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using HyperCodecs.Images.Jbig2;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Codes the Annex A integers and bitmap decisions of the synthetic arithmetic dictionaries.</summary>
internal static class Jbig2ArithmeticDictionaryInput
{
    /// <summary>The states owned separately by each Annex A integer coder.</summary>
    private const int IntegerContexts = 512;

    /// <summary>The fixture never needs more than five bits per arithmetic symbol ID.</summary>
    private const int IdentifierContexts = 32;

    /// <summary>Gets the T.88 arithmetic termination marker.</summary>
    internal static ReadOnlySpan<byte> Terminator => [0xFF, 0xAC];

    /// <summary>Writes an arithmetic dictionary with either direct or refined bitmaps.</summary>
    /// <param name="output">The dictionary payload following its header.</param>
    /// <param name="options">The selected bitmap mode and template.</param>
    /// <param name="definition">The input and new glyph counts.</param>
    /// <param name="contexts">The bitmap states, retained between MQ streams.</param>
    /// <param name="token">Cancels fixture construction.</param>
    internal static void Write(
        ArrayBufferWriter<byte> output,
        in Jbig2DictionaryContextInputOptions options,
        in Jbig2DictionaryContextInputDefinition definition,
        Span<byte> contexts,
        CancellationToken token)
    {
        const int ScratchSize = 512;
        Span<byte> scratch = stackalloc byte[ScratchSize];
        var writer = new Jpeg2000MqWriter(scratch);
        Span<byte> integers = stackalloc byte[ArithmeticIntegers.StateCount];
        Span<byte> identifiers = stackalloc byte[IdentifierContexts];
        integers.Clear();
        identifiers.Clear();
        WriteInteger(ref writer, integers, IntegerContext.Height, Jbig2DictionaryContextInput.Rows);
        var refined = options.Mode == Jbig2DictionaryContextInput.Coding.Refinement;
        for (var index = 0; index < definition.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var width = index == 0 ? Jbig2DictionaryContextInput.GlyphWidth : 0;
            WriteInteger(ref writer, integers, IntegerContext.Width, width);
            var seed = definition.Seed + index;
            if (!refined)
            {
                WriteGeneric(ref writer, options.WideGeneric, seed, contexts);
            }
            else
            {
                WriteAggregate(ref writer, integers, identifiers, contexts, options.Compact, definition with { Seed = seed });
            }
        }

        WriteInteger(ref writer, integers, IntegerContext.Width, null);
        WriteExports(ref writer, integers, definition, refined);
        output.Write(writer.Finish());
        output.Write(Terminator);
    }

    /// <summary>Codes a glyph refined from the original diagonal with a minus-one horizontal offset.</summary>
    /// <param name="writer">The arithmetic stream at the first bitmap decision.</param>
    /// <param name="compact">Whether the template has ten pixels.</param>
    /// <param name="seed">The glyph pattern.</param>
    /// <param name="states">The existing refinement probabilities.</param>
    internal static void WriteRefinement(scoped ref Jpeg2000MqWriter writer, bool compact, int seed, scoped Span<byte> states)
    {
        Span<byte> unused = stackalloc byte[Jbig2DictionaryContextInput.Rows];
        unused.Clear();
        Jbig2HuffmanRefinementInput.WriteGlyph(ref writer, states, new(0, compact, false, seed, 0), 0, unused, 1);
    }

    /// <summary>Codes a single refinement or a pair of overlapping instances as in T.88 Tables 17 and 18.</summary>
    /// <param name="writer">The arithmetic stream after the symbol width.</param>
    /// <param name="integers">The integer context states.</param>
    /// <param name="identifiers">The symbol identifier context states.</param>
    /// <param name="contexts">The bitmap statistics to reuse.</param>
    /// <param name="compact">Whether the refinement template uses ten pixels.</param>
    /// <param name="definition">The reference identifier, glyph seed and composition mode.</param>
    private static void WriteAggregate(
        scoped ref Jpeg2000MqWriter writer,
        scoped Span<byte> integers,
        scoped Span<byte> identifiers,
        scoped Span<byte> contexts,
        bool compact,
        in Jbig2DictionaryContextInputDefinition definition)
    {
        const int Pair = 2;
        WriteInteger(ref writer, integers, IntegerContext.Aggregate, definition.Composite ? Pair : 1);
        if (definition.Composite)
        {
            WriteInteger(ref writer, integers, IntegerContext.Strip, 0);
            WriteInteger(ref writer, integers, IntegerContext.Strip, 0);
            WriteInteger(ref writer, integers, IntegerContext.First, 0);
        }

        WriteIdentifier(ref writer, identifiers, definition.Total, definition.Parent);
        if (definition.Composite)
        {
            WriteInteger(ref writer, integers, IntegerContext.Refined, 1);
            WriteInteger(ref writer, integers, IntegerContext.RefinedWidth, 1);
            WriteInteger(ref writer, integers, IntegerContext.RefinedHeight, 0);
        }

        WriteInteger(ref writer, integers, IntegerContext.RefinedX, -1);
        WriteInteger(ref writer, integers, IntegerContext.RefinedY, 0);
        WriteRefinement(ref writer, compact, definition.Seed, contexts);
        if (!definition.Composite)
        {
            return;
        }

        WriteInteger(ref writer, integers, IntegerContext.Next, -1);
        WriteIdentifier(ref writer, identifiers, definition.Total, definition.Parent);
        WriteInteger(ref writer, integers, IntegerContext.Refined, 0);
        WriteInteger(ref writer, integers, IntegerContext.Next, null);
    }

    /// <summary>Codes the small complete ranges from T.88 Table A.1 used in the fixture.</summary>
    /// <param name="writer">The shared arithmetic stream.</param>
    /// <param name="states">The first byte of all independent integer contexts.</param>
    /// <param name="kind">The integer field being written.</param>
    /// <param name="value">The signed value, or null for the negative-zero out-of-band code.</param>
    private static void WriteInteger(scoped ref Jpeg2000MqWriter writer, scoped Span<byte> states, IntegerContext kind, int? value)
    {
        const int NextRange = 4;
        const int SmallSign = 0b1000;
        const int WideSign = 0b1000000;
        const int WidePrefix = 0b0100000;
        const int SmallBits = 4;
        const int WideBits = 7;
        var magnitude = Math.Abs(value.GetValueOrDefault());
        var negative = value is null or < 0;
        var code = magnitude < NextRange
            ? magnitude | (negative ? SmallSign : 0)
            : (magnitude - NextRange) | (negative ? WideSign : 0) | WidePrefix;
        var bits = magnitude < NextRange ? SmallBits : WideBits;
        WriteTree(ref writer, states.Slice((int)kind * IntegerContexts, IntegerContexts), code, bits);
    }

    /// <summary>Writes a symbol identifier in the binary tree of T.88 Annex A.3.</summary>
    /// <param name="writer">The shared arithmetic stream.</param>
    /// <param name="states">The separate identifier contexts.</param>
    /// <param name="total">The number of symbols declared for the full dictionary.</param>
    /// <param name="identifier">The referenced symbol number.</param>
    private static void WriteIdentifier(scoped ref Jpeg2000MqWriter writer, scoped Span<byte> states, int total, int identifier) =>
        WriteTree(ref writer, states, identifier, BitOperations.Log2((uint)(total - 1)) + 1);

    /// <summary>Walks the initial binary-tree contexts shared by both short integer and identifier codes.</summary>
    /// <param name="writer">The shared arithmetic stream.</param>
    /// <param name="states">The contexts of the current field.</param>
    /// <param name="code">The right-aligned decision bits.</param>
    /// <param name="bits">The number of decision bits.</param>
    private static void WriteTree(scoped ref Jpeg2000MqWriter writer, scoped Span<byte> states, int code, int bits)
    {
        var node = 1;
        for (var remaining = bits - 1; remaining >= 0; remaining--)
        {
            var value = (code >> remaining) & 1;
            writer.Write(ref states[node], value);
            node = (node << 1) | value;
        }
    }

    /// <summary>Emits either the original reference glyph, no exports, or the final newly coded glyph.</summary>
    /// <param name="writer">The arithmetic stream after the final width marker.</param>
    /// <param name="states">The integer states of this dictionary.</param>
    /// <param name="definition">The available glyphs and export choices.</param>
    /// <param name="refined">Whether the dictionary imported the original diagonals.</param>
    private static void WriteExports(
        scoped ref Jpeg2000MqWriter writer,
        scoped Span<byte> states,
        in Jbig2DictionaryContextInputDefinition definition,
        bool refined)
    {
        if (definition.Training && !refined)
        {
            WriteInteger(ref writer, states, IntegerContext.Export, definition.Total);
            return;
        }

        WriteInteger(ref writer, states, IntegerContext.Export, definition.Training ? 0 : definition.Inputs);
        WriteInteger(ref writer, states, IntegerContext.Export, 1);
        if (definition.Training)
        {
            WriteInteger(ref writer, states, IntegerContext.Export, definition.Total - 1);
        }
    }

    /// <summary>Codes a direct bitmap from an independently sampled generic template neighbourhood.</summary>
    /// <param name="writer">The arithmetic stream at the first pixel.</param>
    /// <param name="wide">Whether to use the sixteen-pixel template instead of template three.</param>
    /// <param name="seed">The glyph pattern.</param>
    /// <param name="states">The generic probability states.</param>
    private static void WriteGeneric(scoped ref Jpeg2000MqWriter writer, bool wide, int seed, scoped Span<byte> states)
    {
        ReadOnlySpan<sbyte> offsets = wide
            ? [-0x02, -0x02, -1, -0x02, 0, -0x02, 1, -0x02, 0x02, -0x02,
               -0x03, -1, -0x02, -1, -1, -1, 0, -1, 1, -1, 0x02, -1, 0x03, -1,
               -0x04, 0, -0x03, 0, -0x02, 0, -1, 0]
            : [-0x03, -1, -0x02, -1, -1, -1, 0, -1, 1, -1, 0x02, -1,
               -0x04, 0, -0x03, 0, -0x02, 0, -1, 0];
        for (var y = 0; y < Jbig2DictionaryContextInput.Rows; y++)
        {
            for (var x = 0; x < Jbig2DictionaryContextInput.GlyphWidth; x++)
            {
                var context = 0;
                for (var index = 0; index < offsets.Length; index += sizeof(ushort))
                {
                    context = (context << 1) | Jbig2HuffmanRefinementInput.GlyphPixel(seed, x + offsets[index], y + offsets[index + 1]);
                }

                writer.Write(ref states[context], Jbig2HuffmanRefinementInput.GlyphPixel(seed, x, y));
            }
        }
    }
}
