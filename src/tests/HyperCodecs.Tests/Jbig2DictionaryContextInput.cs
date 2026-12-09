// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using HyperCodecs.Bits;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds original JBIG2 pages that depend on bitmap probabilities from an earlier dictionary.</summary>
internal static class Jbig2DictionaryContextInput
{
    /// <summary>The height of every sample symbol.</summary>
    internal const int Rows = 2;

    /// <summary>The width of every newly defined symbol.</summary>
    internal const int GlyphWidth = 3;

    /// <summary>The flag that loads probabilities from the last referenced dictionary.</summary>
    internal const ushort UsesContexts = 0x0100;

    /// <summary>The flag that keeps the final probabilities available to later dictionaries.</summary>
    internal const ushort RetainsContexts = 0x0200;

    /// <summary>The segment that trains the first set of probabilities.</summary>
    internal const byte TrainingNumber = 4;

    /// <summary>The first dictionary that consumes retained probabilities.</summary>
    internal const byte FirstNumber = 5;

    /// <summary>The second dictionary that consumes retained probabilities.</summary>
    internal const byte LastNumber = 7;

    /// <summary>The segment selecting a custom instance count table.</summary>
    private const byte TableNumber = 6;

    /// <summary>The segment with the two original unrefined diagonals.</summary>
    private const byte DiagonalNumber = 3;

    /// <summary>The number of original symbols in the diagonal dictionary.</summary>
    private const int Originals = 2;

    /// <summary>The number of bits in a pixel byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The maximum bitmap context storage needed by the fixture.</summary>
    private const int BitmapContextCount = 0x10000;

    /// <summary>The byte length width for small integers from T.88 Table B.1.</summary>
    private const int SmallBits = 5;

    /// <summary>The width of the Table B.15 code for minus one.</summary>
    private const int NegativeBits = 3;

    /// <summary>The T.88 Table B.15 code for minus one.</summary>
    private const uint MinusOne = 0b100;

    /// <summary>The flag selecting the custom aggregation count table.</summary>
    private const ushort CustomCount = 0x0080;

    /// <summary>The coding methods exercised by the context fixture.</summary>
    internal enum Coding
    {
        /// <summary>Huffman integers and arithmetic refinement blocks.</summary>
        Huffman = 0,

        /// <summary>Arithmetic integers and direct arithmetic bitmaps.</summary>
        Generic = 1,

        /// <summary>Arithmetic integers and arithmetic refinements.</summary>
        Refinement = 2,
    }

    /// <summary>Controls how the second dictionary reaches the first set of retained statistics.</summary>
    internal enum References
    {
        /// <summary>Both consumers restore the same source snapshot independently.</summary>
        Fork = 0,

        /// <summary>The second consumer restores the first consumer's updated snapshot.</summary>
        Chain = 1,

        /// <summary>The last reference is the lower-numbered dictionary.</summary>
        Reverse = 2,
    }

    /// <summary>Creates a page that draws the newly defined symbols of two context consumers.</summary>
    /// <param name="options">The coding, reference ordering and original pixel seed.</param>
    /// <param name="token">Cancels fixture construction.</param>
    /// <returns>The page, optional globals, and its independently drawn raster.</returns>
    internal static Jbig2DictionaryContextFixture Build(in Jbig2DictionaryContextInputOptions options, CancellationToken token)
    {
        const int Outputs = 2;
        var size = new ImageSize(Outputs * GlyphWidth, Rows);
        var page = new ArrayBufferWriter<byte>();
        var globals = new ArrayBufferWriter<byte>();
        Jbig2HuffmanRefinementInput.WritePageInformation(page, size);
        var training = new byte[BitmapContextCount];
        WriteTraining(options.Global ? globals : page, options, options.Mode != Coding.Generic, training, token);
        WriteConsumers(page, options, training, token);
        WriteText(page, size);

        var pixels = new byte[Rows];
        DrawGlyph(pixels, 0, options.Seed + 1, composite: false);
        DrawGlyph(pixels, GlyphWidth, options.Seed + Originals, options.Composite);
        return new(page.WrittenSpan.ToArray(), globals.WrittenSpan.ToArray(), size, pixels);
    }

    /// <summary>Writes two dictionaries that restore the training contexts or start cold for the control.</summary>
    /// <param name="page">The destination page.</param>
    /// <param name="options">The coding mode and chosen context lineage.</param>
    /// <param name="training">The initial dictionary's final statistics.</param>
    /// <param name="token">Cancels fixture construction.</param>
    private static void WriteConsumers(ArrayBufferWriter<byte> page, in Jbig2DictionaryContextInputOptions options, byte[] training, CancellationToken token)
    {
        var firstState = options.ResetContexts ? new byte[BitmapContextCount] : training.ToArray();
        var firstFlags = options.Path == References.Chain ? (ushort)(UsesContexts | RetainsContexts) : UsesContexts;
        firstFlags = options.ResetContexts ? (ushort)0 : firstFlags;
        var exported = options.Mode == Coding.Generic ? 0 : 1;
        var first = new Jbig2DictionaryContextInputDefinition(1, exported, options.Seed + 1, firstFlags, 0);
        WriteDictionary(page, FirstNumber, [TrainingNumber], options, first, firstState, token);

        var state = options.Path == References.Chain ? firstState : training;
        var imports = exported + (options.Path == References.Fork ? 0 : 1);
        var parent = options.Path == References.Reverse ? exported : 0;
        var flags = (ushort)((options.ResetContexts ? 0 : UsesContexts) | (options.Custom ? CustomCount : 0));
        var second = new Jbig2DictionaryContextInputDefinition(1, imports, options.Seed + Originals, flags, parent) { Composite = options.Composite };
        WriteLastDictionary(page, options, second, state, token);
    }

    /// <summary>Writes the dictionary that trains bitmap statistics before any other dictionary consumes them.</summary>
    /// <param name="output">The page or global stream.</param>
    /// <param name="options">The coding options.</param>
    /// <param name="refined">Whether the glyphs use a reference bitmap.</param>
    /// <param name="states">The bitmap contexts retained for the next dictionary.</param>
    /// <param name="token">Cancels assembly.</param>
    private static void WriteTraining(ArrayBufferWriter<byte> output, in Jbig2DictionaryContextInputOptions options, bool refined, byte[] states, CancellationToken token)
    {
        if (refined)
        {
            Jbig2HuffmanRefinementInput.WriteDiagonalDictionary(output, options.Global ? (byte)0 : (byte)1);
        }

        ReadOnlySpan<byte> references = refined ? [DiagonalNumber] : [];
        var training = new Jbig2DictionaryContextInputDefinition(
            options.Training,
            refined ? Originals : 0,
            options.Seed,
            options.ResetContexts ? (ushort)0 : RetainsContexts,
            0) { Training = true };
        WriteDictionary(output, TrainingNumber, references, options, training, states, token);
    }

    /// <summary>Writes the consumer whose last dictionary reference depends on the configured path.</summary>
    /// <param name="page">The page stream.</param>
    /// <param name="options">The coding and reference order.</param>
    /// <param name="definition">The consumer's symbol counts and initial seed.</param>
    /// <param name="states">The starting bitmap contexts.</param>
    /// <param name="token">Cancels assembly.</param>
    private static void WriteLastDictionary(
        ArrayBufferWriter<byte> page,
        in Jbig2DictionaryContextInputOptions options,
        in Jbig2DictionaryContextInputDefinition definition,
        byte[] states,
        CancellationToken token)
    {
        if (options.ResetContexts)
        {
            states.AsSpan().Clear();
        }

        if (options.Custom)
        {
            const byte Table = 0x35;
            var coded = Convert.FromHexString("200000000100000011C0");
            Jbig2HuffmanRefinementInput.WriteSegment(page, TableNumber, Table, [], coded);
        }

        Span<byte> references = stackalloc byte[GlyphWidth];
        var count = CopyReferences(options.Path, references);
        if (options.Custom)
        {
            references[count] = TableNumber;
            count++;
        }

        WriteDictionary(page, LastNumber, references[..count], options, definition, states, token);
    }

    /// <summary>Writes symbol dictionary references in their file order, not numeric order.</summary>
    /// <param name="path">The chosen dictionary lineage.</param>
    /// <param name="references">The reference number buffer.</param>
    /// <returns>The number of symbol dictionary references.</returns>
    private static int CopyReferences(References path, Span<byte> references)
    {
        references[0] = path == References.Reverse ? FirstNumber : TrainingNumber;
        if (path == References.Fork)
        {
            return 1;
        }

        references[1] = path == References.Reverse ? TrainingNumber : FirstNumber;
        return sizeof(ushort);
    }

    /// <summary>Writes one dictionary and advances its current bitmap probabilities.</summary>
    /// <param name="output">The page or global stream.</param>
    /// <param name="number">The dictionary segment number.</param>
    /// <param name="references">The ordered symbol dictionary and table references.</param>
    /// <param name="options">The bitmap coding mode.</param>
    /// <param name="definition">The symbols to encode.</param>
    /// <param name="states">The starting bitmap contexts, updated during coding.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void WriteDictionary(
        ArrayBufferWriter<byte> output,
        byte number,
        ReadOnlySpan<byte> references,
        in Jbig2DictionaryContextInputOptions options,
        in Jbig2DictionaryContextInputDefinition definition,
        byte[] states,
        CancellationToken token)
    {
        var payload = new ArrayBufferWriter<byte>();
        WriteHeader(payload, options, definition);
        if (options.Mode == Coding.Huffman)
        {
            WriteHuffman(payload, options.Compact, definition, states, token);
        }
        else
        {
            Jbig2ArithmeticDictionaryInput.Write(payload, options, definition, states, token);
        }

        var association = definition.Training && options.Global ? (byte)0 : (byte)1;
        Jbig2HuffmanRefinementInput.WriteSegment(output, number, 0, references, payload.WrittenSpan, association);
    }

    /// <summary>Writes T.88 section 7.4.2.1 flags, templates and counts.</summary>
    /// <param name="payload">The dictionary payload.</param>
    /// <param name="options">The coding mode and template selection.</param>
    /// <param name="definition">The dictionary and symbol counts.</param>
    private static void WriteHeader(ArrayBufferWriter<byte> payload, in Jbig2DictionaryContextInputOptions options, in Jbig2DictionaryContextInputDefinition definition)
    {
        const ushort HuffmanRefinement = 0x0003;
        const ushort ArithmeticRefinement = 0x0002;
        const ushort GenericTemplateThree = 0x0C00;
        const ushort Compact = 0x1000;
        var flags = options.Mode switch
        {
            Coding.Huffman => HuffmanRefinement,
            Coding.Generic => (ushort)0,
            _ => ArithmeticRefinement,
        };

        if (options.Mode != Coding.Huffman && !options.WideGeneric)
        {
            flags |= GenericTemplateThree;
        }

        if (options.Mode != Coding.Generic && options.Compact)
        {
            flags |= Compact;
        }

        Span<byte> header = stackalloc byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16BigEndian(header, (ushort)(flags | definition.Flags));
        payload.Write(header);
        WriteTemplates(payload, options);
        Span<byte> counts = stackalloc byte[sizeof(ulong)];
        var exports = definition.Training && options.Mode == Coding.Generic ? 0 : 1;
        BinaryPrimitives.WriteInt32BigEndian(counts, exports);
        BinaryPrimitives.WriteInt32BigEndian(counts[sizeof(uint)..], definition.Count);
        payload.Write(counts);
    }

    /// <summary>Writes the adaptive positions in the dictionary's selected templates.</summary>
    /// <param name="payload">The dictionary payload.</param>
    /// <param name="options">The coding mode and template selection.</param>
    private static void WriteTemplates(ArrayBufferWriter<byte> payload, in Jbig2DictionaryContextInputOptions options)
    {
        if (options.Mode != Coding.Huffman)
        {
            ReadOnlySpan<byte> generic = options.WideGeneric
                ? [0x03, 0xFF, 0xFD, 0xFF, 0x02, 0xFE, 0xFE, 0xFE]
                : [0x02, 0xFF];
            payload.Write(generic);
        }

        if (options.Mode == Coding.Generic || options.Compact)
        {
            return;
        }

        ReadOnlySpan<byte> refinement = [0xFE, 0xFF, 0, 0xFE];
        payload.Write(refinement);
    }

    /// <summary>Writes refinements with Huffman framing, preserving arithmetic statistics across each block.</summary>
    /// <param name="payload">The dictionary bytes.</param>
    /// <param name="compact">Whether to use the compact refinement template.</param>
    /// <param name="definition">The symbols to encode.</param>
    /// <param name="states">The bitmap contexts, updated during refinement coding.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void WriteHuffman(ArrayBufferWriter<byte> payload, bool compact, in Jbig2DictionaryContextInputDefinition definition, byte[] states, CancellationToken token)
    {
        const int Scratch = 32;
        const uint HeightTwo = 0b10;
        const uint WidthThree = 0b1110000;
        const int WidthThreeBits = 7;
        const uint EndClass = 0b111111;
        const int EndClassBits = 6;
        Span<byte> scratch = stackalloc byte[Scratch];
        var writer = new MostSignificantBitWriter(scratch);
        writer.Write(HeightTwo, sizeof(ushort));
        var bits = BitOperations.Log2((uint)(definition.Total - 1)) + 1;
        for (var index = 0; index < definition.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            writer.Write(index == 0 ? WidthThree : 0, index == 0 ? WidthThreeBits : 1);
            writer.Write((definition.Flags & CustomCount) == 0 ? 1U : 0, SmallBits);
            writer.Write((uint)definition.Parent, bits);
            writer.Write(MinusOne, NegativeBits);
            writer.Write(0, 1);
            WriteRefinementBlock(payload, ref writer, compact, definition.Seed + index, states);
        }

        writer.Write(EndClass, EndClassBits);
        writer.Write(definition.Training ? 0 : (uint)definition.Inputs, SmallBits);
        writer.Write(1, SmallBits);
        if (definition.Training)
        {
            writer.Write((uint)(definition.Total - 1), SmallBits);
        }

        _ = writer.Complete();
        payload.Write(writer.WrittenSpan);
    }

    /// <summary>Writes one bounded arithmetic refinement block.</summary>
    /// <param name="payload">The dictionary bytes.</param>
    /// <param name="writer">The Huffman stream at the block length.</param>
    /// <param name="compact">Whether to use the compact template.</param>
    /// <param name="seed">The glyph pattern.</param>
    /// <param name="states">The current refinement probabilities.</param>
    private static void WriteRefinementBlock(ArrayBufferWriter<byte> payload, scoped ref MostSignificantBitWriter writer, bool compact, int seed, byte[] states)
    {
        const int Scratch = 16;
        Span<byte> coded = stackalloc byte[Scratch];
        var arithmeticWriter = new Jpeg2000MqWriter(coded);
        Jbig2ArithmeticDictionaryInput.WriteRefinement(ref arithmeticWriter, compact, seed, states);
        var data = arithmeticWriter.Finish();
        writer.Write((uint)(data.Length + sizeof(ushort)), SmallBits);
        _ = writer.Complete();
        payload.Write(writer.WrittenSpan);
        writer.ResetOutput();
        payload.Write(data);
        payload.Write(Jbig2ArithmeticDictionaryInput.Terminator);
    }

    /// <summary>Writes one Huffman strip displaying the two new symbol exports side by side.</summary>
    /// <param name="page">The complete page stream.</param>
    /// <param name="size">The two-glyph page dimensions.</param>
    private static void WriteText(ArrayBufferWriter<byte> page, ImageSize size)
    {
        const int RegionHeader = 17;
        const int RunTableBytes = 18;
        const int PositionBits = 11;
        const int DeltaBits = 3;
        const ushort HuffmanTopLeft = 0x0011;
        const byte Text = 0x06;
        const byte Number = 8;
        const uint NextPosition = 0b001;
        const uint EndStrip = 0b01;
        Span<byte> data = stackalloc byte[RegionHeader + sizeof(ulong) + RunTableBytes + sizeof(uint)];
        data.Clear();
        Jbig2HuffmanRefinementInput.WriteSize(data, size);
        BinaryPrimitives.WriteUInt16BigEndian(data[RegionHeader..], HuffmanTopLeft);
        BinaryPrimitives.WriteUInt32BigEndian(data[(RegionHeader + sizeof(uint))..], Originals);
        data[RegionHeader + sizeof(ulong)] = 1;
        var prefix = data[..(RegionHeader + sizeof(ulong) + RunTableBytes)];
        var writer = new MostSignificantBitWriter(data[prefix.Length..]);
        writer.Write(0, PositionBits + 1);
        writer.Write(NextPosition, DeltaBits);
        writer.Write(1, 1);
        writer.Write(EndStrip, sizeof(ushort));
        var length = writer.Complete();
        Jbig2HuffmanRefinementInput.WriteSegment(page, Number, Text, [FirstNumber, LastNumber], data[..(prefix.Length + length)]);
    }

    /// <summary>Draws one glyph in the independent white-one PDF sample oracle.</summary>
    /// <param name="pixels">The packed output rows.</param>
    /// <param name="start">The first destination column.</param>
    /// <param name="seed">The glyph pattern.</param>
    /// <param name="composite">Whether a second diagonal is overlaid at column one.</param>
    private static void DrawGlyph(Span<byte> pixels, int start, int seed, bool composite)
    {
        for (var y = 0; y < Rows; y++)
        {
            for (var x = 0; x < GlyphWidth; x++)
            {
                var white = composite && x == y + 1 ? 0 : 1 - Jbig2HuffmanRefinementInput.GlyphPixel(seed, x, y);
                pixels[y] |= (byte)(white << (ByteBits - 1 - start - x));
            }
        }
    }
}
