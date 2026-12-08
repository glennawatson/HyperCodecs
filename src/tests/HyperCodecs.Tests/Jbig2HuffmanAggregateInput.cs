// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Bits;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds a composite dictionary symbol from independently coded T.88 fields and glyph samples.</summary>
internal static class Jbig2HuffmanAggregateInput
{
    /// <summary>The size of the original diagonal glyph.</summary>
    private const int Rows = 2;

    /// <summary>The width of a refined component.</summary>
    private const int GlyphWidth = 3;

    /// <summary>The fixed identifier width for two imported and three new symbols.</summary>
    private const int IdentifierBits = 3;

    /// <summary>The identifier of the first refined symbol.</summary>
    private const uint FirstRefined = 2;

    /// <summary>The identifier of the composite symbol, which is unavailable until completed.</summary>
    private const uint UnavailableIdentifier = 4;

    /// <summary>The B.2 end-of-height-class prefix.</summary>
    private const uint EndClass = 0b111111;

    /// <summary>The width of the B.2 end-of-height-class prefix.</summary>
    private const int EndClassBits = 6;

    /// <summary>The B.8 end-of-strip prefix and width.</summary>
    private const uint EndStrip = 0b01;

    /// <summary>The combined initial strip and zero-origin codes from B.11 and B.6.</summary>
    private const int StripOriginBits = 11;

    /// <summary>The bits in one packed output byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The size of the one-symbol region including its headers and Huffman data.</summary>
    private const int TextLength = 17 + sizeof(uint) + sizeof(uint) + 18 + sizeof(ushort);

    /// <summary>Optional malformed fields in an otherwise valid dictionary.</summary>
    internal enum InputDefect
    {
        /// <summary>All fields are valid.</summary>
        None = 0,

        /// <summary>The height class terminates before defining any symbols.</summary>
        EmptyClass = 1,

        /// <summary>The first refinement advertises zero instances.</summary>
        ZeroInstances = 2,

        /// <summary>The first refinement references itself.</summary>
        SingleSelfReference = 3,

        /// <summary>The composite symbol has a self-reference.</summary>
        CompositeSelfReference = 4,

        /// <summary>The final height class exceeds the declared new symbol count.</summary>
        ExtraWidth = 5,
    }

    /// <summary>Builds an embedded page that displays the last export of a dependent dictionary.</summary>
    /// <param name="options">The layout, table selection and optional framing defect.</param>
    /// <param name="token">Cancels fixture generation.</param>
    /// <returns>The page and independently drawn packed raster.</returns>
    internal static Jbig2HuffmanRefinementFixture Build(Jbig2HuffmanAggregateInputOptions options, CancellationToken token)
    {
        const byte Imports = 3;
        const byte CustomTable = 4;
        const byte Aggregates = 5;
        const byte TextType = 0x06;
        var size = new ImageSize(options.Instances * GlyphWidth, Rows);
        var stride = (size.Width + ByteBits - 1) / ByteBits;
        var pixels = new byte[stride * Rows];
        var page = new ArrayBufferWriter<byte>();
        Jbig2HuffmanRefinementInput.WritePageInformation(page, size);
        Jbig2HuffmanRefinementInput.WriteDiagonalDictionary(page);
        if (options.Custom)
        {
            // Table 4 encodes 1 through 16. Unlike B.1 its first range starts at 1.
            page.Write(Convert.FromHexString("000000043501010000000A200000000100000011C0"));
        }

        var dictionary = new ArrayBufferWriter<byte>();
        WriteHeader(dictionary, options);
        WriteSymbols(dictionary, options, pixels, stride, token);
        ReadOnlySpan<byte> references = options.Custom ? [Imports, CustomTable] : [Imports];
        Jbig2HuffmanRefinementInput.WriteSegment(page, Aggregates, 0, references, dictionary.WrittenSpan);
        var displayedDictionary = WriteReexports(page, Aggregates, options.Reexports, token);

        Span<byte> region = stackalloc byte[TextLength];
        WriteText(region, size);
        Jbig2HuffmanRefinementInput.WriteSegment(page, (uint)displayedDictionary + 1, TextType, [displayedDictionary], region);
        return new(page.WrittenSpan.ToArray(), pixels, size);
    }

    /// <summary>Optionally adds a chain of dictionaries that only re-export earlier symbols.</summary>
    /// <param name="page">The destination page.</param>
    /// <param name="aggregate">The first dictionary's segment number.</param>
    /// <param name="count">The number of additional dictionaries.</param>
    /// <param name="token">Cancels assembly.</param>
    /// <returns>The final segment number that the text region must reference.</returns>
    private static byte WriteReexports(ArrayBufferWriter<byte> page, byte aggregate, int count, CancellationToken token)
    {
        var last = aggregate;
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            var next = (byte)(last + 1);

            // The extra reference reaches a dependency that was already visited further up the chain.
            var sharesDependency = index == count - 1 && last != aggregate;
            ReadOnlySpan<byte> references = sharesDependency ? [last, aggregate] : [last];
            ReadOnlySpan<byte> reexport = sharesDependency
                ? [0x10, 0x03, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0x42]
                : [0x10, 0x03, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0x40];
            Jbig2HuffmanRefinementInput.WriteSegment(page, next, 0, references, reexport);
            last = next;
        }

        return last;
    }

    /// <summary>Writes the dictionary flags, selected template and symbol counts.</summary>
    /// <param name="output">The dictionary payload.</param>
    /// <param name="options">The template and table choice.</param>
    private static void WriteHeader(ArrayBufferWriter<byte> output, Jbig2HuffmanAggregateInputOptions options)
    {
        const ushort HuffmanAggregate = 0x0003;
        const ushort Compact = 0x1000;
        const ushort CustomCount = 0x0080;
        const int NewSymbols = 3;
        Span<byte> header = stackalloc byte[sizeof(ushort) + sizeof(ulong) + sizeof(uint)];
        var flags = HuffmanAggregate | (options.Compact ? Compact : 0) | (options.Custom ? CustomCount : 0);
        BinaryPrimitives.WriteUInt16BigEndian(header, (ushort)flags);
        var offset = sizeof(ushort);
        if (!options.Compact)
        {
            ReadOnlySpan<byte> template = [0xFE, 0xFF, 0, 0xFE];
            template.CopyTo(header[offset..]);
            offset += template.Length;
        }

        BinaryPrimitives.WriteInt32BigEndian(header[offset..], 1);
        BinaryPrimitives.WriteInt32BigEndian(header[(offset + sizeof(uint))..], NewSymbols);
        output.Write(header[..(offset + sizeof(ulong))]);
    }

    /// <summary>Writes two single refinements followed by a text-coded composition in the same height class.</summary>
    /// <param name="output">The dictionary payload.</param>
    /// <param name="options">The layout and drawing seed.</param>
    /// <param name="pixels">The expected packed page raster.</param>
    /// <param name="stride">The expected packed row stride.</param>
    /// <param name="token">Cancels assembly.</param>
    private static void WriteSymbols(ArrayBufferWriter<byte> output, Jbig2HuffmanAggregateInputOptions options, Span<byte> pixels, int stride, CancellationToken token)
    {
        const int ContextCount = 8192;
        const int HeaderScratch = 32;
        const uint HeightTwo = 0b10;
        const int SkipFour = 4;
        var contexts = new byte[ContextCount];
        Span<byte> fields = stackalloc byte[HeaderScratch];
        Span<byte> unusedPixels = stackalloc byte[Rows];
        unusedPixels.Clear();
        scoped var writer = new MostSignificantBitWriter(fields);
        writer.Write(HeightTwo, sizeof(ushort));
        if (options.Defect == InputDefect.EmptyClass)
        {
            writer.Write(EndClass, EndClassBits);
            Flush(output, ref writer);
            return;
        }

        WriteWidth(ref writer, GlyphWidth);
        WriteCount(ref writer, options.Defect == InputDefect.ZeroInstances ? 0 : 1, options.Custom);
        writer.Write(options.Defect == InputDefect.SingleSelfReference ? FirstRefined : 0, IdentifierBits);
        WriteRefinement(output, ref writer, contexts, options, 0, unusedPixels, 1);

        WriteWidth(ref writer, 0);
        WriteCount(ref writer, 1, options.Custom);
        writer.Write(0, IdentifierBits);
        WriteRefinement(output, ref writer, contexts, options with { Seed = options.Seed + 1 }, 0, unusedPixels, 1);

        WriteWidth(ref writer, (options.Instances - 1) * GlyphWidth);
        WriteCount(ref writer, options.Instances, options.Custom);
        WriteComposition(output, ref writer, contexts, options, pixels, stride, token);
        writer.Write(options.Defect == InputDefect.ExtraWidth ? 0U : EndClass, options.Defect == InputDefect.ExtraWidth ? 1 : EndClassBits);
        WriteCount(ref writer, SkipFour, custom: false);
        WriteCount(ref writer, 1, custom: false);
        Flush(output, ref writer);
    }

    /// <summary>Writes an aggregate strip with both reused and inline refined components.</summary>
    /// <param name="output">The dictionary payload.</param>
    /// <param name="writer">The Huffman stream at the first strip.</param>
    /// <param name="contexts">The dictionary's existing refinement states.</param>
    /// <param name="options">The layout and drawing seed.</param>
    /// <param name="pixels">The expected packed page raster.</param>
    /// <param name="stride">The expected packed row stride.</param>
    /// <param name="token">Cancels assembly.</param>
    private static void WriteComposition(
        ArrayBufferWriter<byte> output,
        scoped ref MostSignificantBitWriter writer,
        byte[] contexts,
        Jbig2HuffmanAggregateInputOptions options,
        scoped Span<byte> pixels,
        int stride,
        CancellationToken token)
    {
        const int PatternCycle = 3;
        const int DeltaBits = 3;
        const uint NextPosition = 0b001;
        const uint WidthPlusOne = 0b101;
        writer.Write(0, StripOriginBits);
        for (var glyph = 0; glyph < options.Instances; glyph++)
        {
            token.ThrowIfCancellationRequested();
            var phase = (uint)glyph % PatternCycle;
            if (phase == PatternCycle - 1)
            {
                writer.Write(0, IdentifierBits);
                writer.Write(1, 1);
                writer.Write(WidthPlusOne, DeltaBits); // Table B.15.
                writer.Write(0, 1); // Height is unchanged.
                WriteRefinement(output, ref writer, contexts, options, glyph, pixels, stride);
            }
            else
            {
                var identifier = options.Defect == InputDefect.CompositeSelfReference ? UnavailableIdentifier : FirstRefined + phase;
                writer.Write(identifier, IdentifierBits);
                writer.Write(0, 1);
                DrawDirect(pixels, stride, glyph, options.Seed + (int)phase);
            }

            var last = glyph == options.Instances - 1;
            writer.Write(last ? EndStrip : NextPosition, last ? sizeof(ushort) : DeltaBits);
            output.Write(writer.WrittenSpan);
            writer.ResetOutput();
        }
    }

    /// <summary>Writes the common reference origin and one aligned refinement payload.</summary>
    /// <param name="output">The dictionary payload.</param>
    /// <param name="writer">The Huffman stream at the refinement deltas.</param>
    /// <param name="contexts">The dictionary-wide probability states.</param>
    /// <param name="options">The template and pixel pattern.</param>
    /// <param name="glyph">The output component index.</param>
    /// <param name="pixels">The expected packed raster.</param>
    /// <param name="stride">The expected packed row stride.</param>
    private static void WriteRefinement(
        ArrayBufferWriter<byte> output,
        scoped ref MostSignificantBitWriter writer,
        byte[] contexts,
        Jbig2HuffmanAggregateInputOptions options,
        int glyph,
        scoped Span<byte> pixels,
        int stride)
    {
        const int MqScratch = 16;
        const uint LeftOne = 0b100;
        const int DeltaBits = 3;
        Span<byte> coded = stackalloc byte[MqScratch];
        var arithmeticWriter = new Jpeg2000MqWriter(coded);
        Jbig2HuffmanRefinementInput.WriteGlyph(ref arithmeticWriter, contexts, new(0, options.Compact, false, options.Seed, 0), glyph, pixels, stride);
        var data = arithmeticWriter.Finish();
        writer.Write(LeftOne, DeltaBits);
        writer.Write(0, 1);
        WriteCount(ref writer, data.Length + sizeof(ushort), custom: false);
        Flush(output, ref writer);
        output.Write(data);
        ReadOnlySpan<byte> marker = [0xFF, 0xAC];
        output.Write(marker);
    }

    /// <summary>Draws a known unrefined component of the composition into the sample oracle.</summary>
    /// <param name="pixels">The packed raster.</param>
    /// <param name="stride">The packed row stride.</param>
    /// <param name="glyph">The positioned component.</param>
    /// <param name="phase">The known raster's pattern phase.</param>
    private static void DrawDirect(scoped Span<byte> pixels, int stride, int glyph, int phase)
    {
        for (var y = 0; y < Rows; y++)
        {
            for (var x = 0; x < GlyphWidth; x++)
            {
                if (Jbig2HuffmanRefinementInput.GlyphPixel(phase, x, y) == 0)
                {
                    Jbig2HuffmanRefinementInput.MakeWhite(pixels, stride, (glyph * GlyphWidth) + x, y);
                }
            }
        }
    }

    /// <summary>Writes the positive ranges used from width table B.2.</summary>
    /// <param name="writer">The Huffman stream at a width delta.</param>
    /// <param name="delta">A nonnegative multiple of the component width.</param>
    private static void WriteWidth(scoped ref MostSignificantBitWriter writer, int delta)
    {
        const int ShortRange = 3;
        const int MiddleRange = 11;
        const int LongRange = 75;
        const int ShortBits = 7;
        const int MiddleBits = 11;
        const int LongPrefixBits = 6;
        const int WordBits = sizeof(uint) * ByteBits;
        const uint ShortBase = 0b1110000;
        const uint MiddleBase = 0b11110000000;
        const uint LongPrefix = 0b111110;
        switch (delta)
        {
            case 0:
                {
                    writer.Write(0, 1);
                    break;
                }

            case < MiddleRange:
                {
                    writer.Write(ShortBase | (uint)(delta - ShortRange), ShortBits);
                    break;
                }

            case < LongRange:
                {
                    writer.Write(MiddleBase | (uint)(delta - MiddleRange), MiddleBits);
                    break;
                }

            default:
                {
                    writer.Write(LongPrefix, LongPrefixBits);
                    writer.Write((uint)(delta - LongRange), WordBits);
                    break;
                }
        }
    }

    /// <summary>Writes the count ranges needed by the synthetic dictionaries.</summary>
    /// <param name="writer">The Huffman stream at a count field.</param>
    /// <param name="count">The count to encode.</param>
    /// <param name="custom">Whether the small range starts at one instead of zero.</param>
    private static void WriteCount(scoped ref MostSignificantBitWriter writer, int count, bool custom)
    {
        const int SmallRange = 16;
        const int MediumRange = 272;
        const int SmallBits = 5;
        const int MediumBits = 10;
        const int LargeBits = 19;
        const uint MediumBase = 0b1000000000;
        const uint LargeBase = 0b1100000000000000000;
        if (count < SmallRange)
        {
            writer.Write((uint)(count - (custom ? 1 : 0)), SmallBits);
        }
        else if (count < MediumRange)
        {
            writer.Write(MediumBase | (uint)(count - SmallRange), MediumBits);
        }
        else
        {
            writer.Write(LargeBase | (uint)(count - MediumRange), LargeBits);
        }
    }

    /// <summary>Pads the current block with zero bits and starts a fresh byte-aligned block.</summary>
    /// <param name="output">The complete dictionary payload.</param>
    /// <param name="writer">The Huffman stream's pending data.</param>
    private static void Flush(ArrayBufferWriter<byte> output, scoped ref MostSignificantBitWriter writer)
    {
        _ = writer.Complete();
        output.Write(writer.WrittenSpan);
        writer.ResetOutput();
    }

    /// <summary>Builds a text region that draws the sole exported symbol at the page origin.</summary>
    /// <param name="region">The text region payload.</param>
    /// <param name="size">The dimensions of the composite symbol.</param>
    private static void WriteText(Span<byte> region, ImageSize size)
    {
        const int RegionHeader = 17;
        const ushort HuffmanTopLeft = 0x0011;
        const byte EndStripByte = 0x04;
        region.Clear();
        Jbig2HuffmanRefinementInput.WriteSize(region, size);
        BinaryPrimitives.WriteUInt16BigEndian(region[RegionHeader..], HuffmanTopLeft);
        BinaryPrimitives.WriteUInt32BigEndian(region[(RegionHeader + sizeof(uint))..], 1);
        region[RegionHeader + sizeof(ulong)] = 1;
        region[^1] = EndStripByte;
    }
}
