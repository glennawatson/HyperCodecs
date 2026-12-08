// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Bits;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Constructs synthetic T.88 text strips containing bounded Huffman-controlled refinements.</summary>
internal static class Jbig2HuffmanRefinementInput
{
    /// <summary>The packed sample byte width.</summary>
    private const int ByteBits = 8;

    /// <summary>The source dictionary's glyph dimensions.</summary>
    private const int OriginalSide = 2;

    /// <summary>The width of each refined glyph.</summary>
    private const int RefinedWidth = 3;

    /// <summary>The number of Huffman run table bytes preceding the strip.</summary>
    private const int RunTableBytes = 18;

    /// <summary>The size of the page information payload.</summary>
    private const int PageDataLength = 19;

    /// <summary>Builds a page with refined glyphs followed by one unrefined dictionary symbol.</summary>
    /// <param name="options">The number of glyphs, template and Huffman table selection.</param>
    /// <param name="token">Cancels fixture generation.</param>
    /// <returns>The packed PDF sample oracle and its encoded page.</returns>
    internal static Jbig2HuffmanRefinementFixture Build(Jbig2HuffmanRefinementInputOptions options, CancellationToken token)
    {
        var size = new ImageSize((options.Count * RefinedWidth) + OriginalSide, OriginalSide);
        var stride = (size.Width + ByteBits - 1) / ByteBits;
        var pixels = new byte[stride * size.Height];
        var page = new ArrayBufferWriter<byte>();
        WritePageInformation(page, size);

        WriteDiagonalDictionary(page);
        if (options.Custom)
        {
            // Table 4 represents -1 as 0. Table 5 represents the values 0 through 15 with one prefix and four suffix bits.
            page.Write(Convert.FromHexString("000000043501010000000A00FFFFFFFF0000000080"));
            page.Write(Convert.FromHexString("000000053501010000000A200000000000000010C0"));
        }

        var payload = EncodeText(size, stride, options, pixels, token);
        ReadOnlySpan<byte> references = options.Custom ? [0x03, 0x04, 0x05] : [0x03];
        WriteSegment(page, 0x06, 0x06, references, payload);
        return new(page.WrittenSpan.ToArray(), pixels, size);
    }

    /// <summary>Writes two 2×2 diagonals as an uncompressed collective bitmap.</summary>
    /// <param name="page">The destination for the source dictionary.</param>
    internal static void WriteDiagonalDictionary(ArrayBufferWriter<byte> page) => WriteDiagonalDictionary(page, 1);

    /// <summary>Writes the original diagonal symbols with the given page association.</summary>
    /// <param name="output">The destination for the dictionary.</param>
    /// <param name="association">The page number, or zero for global symbols.</param>
    internal static void WriteDiagonalDictionary(ArrayBufferWriter<byte> output, byte association)
    {
        const uint Number = 3;
        WriteSegment(output, Number, 0, [], Convert.FromHexString("00010000000200000002B3F00090600080"), association);
    }

    /// <summary>Writes page metadata including the actual generated width.</summary>
    /// <param name="page">The destination for the segment.</param>
    /// <param name="size">The page dimensions.</param>
    internal static void WritePageInformation(ArrayBufferWriter<byte> page, ImageSize size)
    {
        Span<byte> information = stackalloc byte[PageDataLength];
        information.Clear();
        WriteSize(information, size);
        information[sizeof(ulong) * sizeof(ushort)] = 1;
        WriteSegment(page, 1, 0x30, [], information);
    }

    /// <summary>Codes a synthetic glyph and records its independent raster position.</summary>
    /// <param name="writer">The new MQ code register.</param>
    /// <param name="states">The region's existing probability estimates.</param>
    /// <param name="options">The chosen template and pattern seed.</param>
    /// <param name="glyph">The zero-based refined glyph index.</param>
    /// <param name="pixels">The expected PDF samples.</param>
    /// <param name="stride">The expected packed row stride.</param>
    internal static void WriteGlyph(scoped ref Jpeg2000MqWriter writer, scoped Span<byte> states, Jbig2HuffmanRefinementInputOptions options, int glyph, scoped Span<byte> pixels, int stride)
    {
        var phase = glyph + options.Seed;
        for (var y = 0; y < OriginalSide; y++)
        {
            for (var x = 0; x < RefinedWidth; x++)
            {
                var black = GlyphPixel(phase, x, y);
                writer.Write(ref states[Context(options.Compact, phase, x, y)], black);
                if (black == 0)
                {
                    MakeWhite(pixels, stride, (glyph * RefinedWidth) + x, y);
                }
            }
        }
    }

    /// <summary>Returns a pixel of the synthetic glyph, extended with white outside its bounds.</summary>
    /// <param name="phase">The pattern selector.</param>
    /// <param name="x">The column relative to the glyph.</param>
    /// <param name="y">The row relative to the glyph.</param>
    /// <returns>The black-one sample.</returns>
    internal static int GlyphPixel(int phase, int x, int y)
    {
        const int Period = 3;
        return (uint)x < RefinedWidth && (uint)y < OriginalSide && (uint)(x + y + phase) % Period != 0 ? 1 : 0;
    }

    /// <summary>Sets a visible PDF sample to white.</summary>
    /// <param name="pixels">The packed reference image.</param>
    /// <param name="stride">The bytes per packed row.</param>
    /// <param name="x">The target column.</param>
    /// <param name="y">The target row.</param>
    internal static void MakeWhite(Span<byte> pixels, int stride, int x, int y) =>
        pixels[(y * stride) + (x / ByteBits)] |= (byte)(1 << (ByteBits - 1 - (x % ByteBits)));

    /// <summary>Writes a page-associated segment with short reference numbers.</summary>
    /// <param name="output">The file writer.</param>
    /// <param name="number">The segment number.</param>
    /// <param name="type">The segment type.</param>
    /// <param name="references">The segment numbers in reference order.</param>
    /// <param name="data">The payload.</param>
    internal static void WriteSegment(ArrayBufferWriter<byte> output, uint number, byte type, ReadOnlySpan<byte> references, ReadOnlySpan<byte> data) =>
        WriteSegment(output, number, type, references, data, 1);

    /// <summary>Writes a page or global segment with short reference numbers.</summary>
    /// <param name="output">The file writer.</param>
    /// <param name="number">The segment number.</param>
    /// <param name="type">The segment type.</param>
    /// <param name="references">The segment numbers in reference order.</param>
    /// <param name="data">The payload.</param>
    /// <param name="association">The page number, or zero for a global segment.</param>
    internal static void WriteSegment(ArrayBufferWriter<byte> output, uint number, byte type, ReadOnlySpan<byte> references, ReadOnlySpan<byte> data, byte association)
    {
        const int ReferenceOffset = sizeof(uint) + sizeof(ushort);
        const int CountShift = 5;
        const byte SymbolDictionary = 0;
        const byte CodedTable = 0x35;
        var length = ReferenceOffset + references.Length + 1 + sizeof(uint);
        var header = output.GetSpan(length);
        BinaryPrimitives.WriteUInt32BigEndian(header, number);
        header[sizeof(uint)] = type;
        var keep = type is SymbolDictionary or CodedTable ? (1 << (references.Length + 1)) - 1 : 0;
        header[sizeof(uint) + 1] = (byte)((references.Length << CountShift) | keep);
        references.CopyTo(header[ReferenceOffset..]);
        header[length - sizeof(uint) - 1] = association;
        BinaryPrimitives.WriteInt32BigEndian(header[(length - sizeof(uint))..], data.Length);
        output.Advance(length);
        output.Write(data);
    }

    /// <summary>Writes the size to a standard region or page payload.</summary>
    /// <param name="output">The payload.</param>
    /// <param name="size">The visible dimensions.</param>
    internal static void WriteSize(Span<byte> output, ImageSize size)
    {
        BinaryPrimitives.WriteInt32BigEndian(output, size.Width);
        BinaryPrimitives.WriteInt32BigEndian(output[sizeof(uint)..], size.Height);
    }

    /// <summary>Builds the mixed Huffman and arithmetic text region.</summary>
    /// <param name="size">The text region dimensions.</param>
    /// <param name="stride">The packed reference stride.</param>
    /// <param name="options">The fixture's wire choices.</param>
    /// <param name="pixels">The expected PDF samples.</param>
    /// <param name="token">Cancels assembly.</param>
    /// <returns>The complete text segment payload.</returns>
    private static byte[] EncodeText(ImageSize size, int stride, Jbig2HuffmanRefinementInputOptions options, Span<byte> pixels, CancellationToken token)
    {
        const int RegionHeader = (sizeof(ulong) * sizeof(ushort)) + 1;
        const ushort HuffmanRefineAndTopLeft = 0x0013;
        const ushort CompactTemplate = 0x8000;
        const ushort CustomXAndLength = 0x4C00;
        const ushort WideDeltas = 0x1540;
        var output = new ArrayBufferWriter<byte>();
        var flags = output.GetSpan(RegionHeader + sizeof(uint));
        flags[..RegionHeader].Clear();
        WriteSize(flags, size);
        BinaryPrimitives.WriteUInt16BigEndian(flags[RegionHeader..], options.Compact ? (ushort)(HuffmanRefineAndTopLeft | CompactTemplate) : HuffmanRefineAndTopLeft);
        var tableFlags = (options.Custom ? CustomXAndLength : 0) | (options.WideDeltas ? WideDeltas : 0);
        BinaryPrimitives.WriteUInt16BigEndian(flags[(RegionHeader + sizeof(ushort))..], (ushort)tableFlags);
        output.Advance(RegionHeader + sizeof(uint));
        if (!options.Compact)
        {
            ReadOnlySpan<byte> offsets = [0xFE, 0xFF, 0, 0xFE];
            output.Write(offsets);
        }

        const int SymbolCountBytes = sizeof(uint);
        var symbols = output.GetSpan(SymbolCountBytes + RunTableBytes);
        symbols[..(SymbolCountBytes + RunTableBytes)].Clear();
        BinaryPrimitives.WriteInt32BigEndian(symbols, options.Count + 1);
        symbols[SymbolCountBytes] = 1;
        output.Advance(SymbolCountBytes + RunTableBytes);
        WriteStrip(output, stride, options, pixels, token);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes separate arithmetic blocks without resetting the text region's probability states.</summary>
    /// <param name="output">The Huffman text and its embedded arithmetic bytes.</param>
    /// <param name="stride">The output sample stride.</param>
    /// <param name="options">The number and shape of refinements.</param>
    /// <param name="pixels">The expected packed PDF samples.</param>
    /// <param name="token">Cancels fixture generation.</param>
    private static void WriteStrip(ArrayBufferWriter<byte> output, int stride, Jbig2HuffmanRefinementInputOptions options, Span<byte> pixels, CancellationToken token)
    {
        const int FixedFieldsBytes = 16;
        const int InitialPositionBits = 11;
        const int StateCount = 8192;
        const uint NextDelta = 0b001;
        const int NextDeltaBits = 3;
        const uint OutOfBand = 0b01;
        var contexts = new byte[StateCount];
        Span<byte> fields = stackalloc byte[FixedFieldsBytes];
        Span<byte> coded = stackalloc byte[FixedFieldsBytes];
        var huffman = new MostSignificantBitWriter(fields);
        huffman.Write(0, InitialPositionBits);
        for (var glyph = 0; glyph < options.Count; glyph++)
        {
            token.ThrowIfCancellationRequested();
            var arithmeticWriter = new Jpeg2000MqWriter(coded);
            WriteGlyph(ref arithmeticWriter, contexts, options, glyph, pixels, stride);
            var data = arithmeticWriter.Finish();
            var length = data.Length + sizeof(ushort) + options.LengthDelta;
            WriteRefinementFields(ref huffman, options, length);
            _ = huffman.Complete();
            output.Write(huffman.WrittenSpan);
            output.Write(data);
            ReadOnlySpan<byte> marker = [0xFF, 0xAC];
            output.Write(marker);
            huffman.ResetOutput();
            huffman.Write(NextDelta, NextDeltaBits);
        }

        // Select the opposite diagonal, leave it unrefined and close the strip.
        huffman.Write(1, 1);
        huffman.Write(0, 1);
        huffman.Write(OutOfBand, sizeof(ushort));
        _ = huffman.Complete();
        output.Write(huffman.WrittenSpan);
        var last = options.Count * RefinedWidth;
        MakeWhite(pixels, stride, last, 0);
        MakeWhite(pixels, stride, last + 1, 1);
    }

    /// <summary>Writes the delta geometry and bounded arithmetic length using the selected prefix tables.</summary>
    /// <param name="writer">The Huffman writer at the symbol identifier.</param>
    /// <param name="options">The selected displacement tables.</param>
    /// <param name="length">The complete arithmetic block length or a malformed test size.</param>
    private static void WriteRefinementFields(scoped ref MostSignificantBitWriter writer, Jbig2HuffmanRefinementInputOptions options, int length)
    {
        const uint PlusOne = 0b110;
        const uint MinusOne = 0b101;
        const uint WidePlusOne = 0b101;
        const uint WideMinusOne = 0b100;
        const int DeltaBits = 3;
        const int SizeBits = 5;
        writer.Write(0, 1); // Symbol zero.
        writer.Write(1, 1); // The instance has a refinement bitmap.
        writer.Write(options.WideDeltas ? WidePlusOne : PlusOne, DeltaBits);
        writer.Write(0, 1); // Height does not change.
        var x = options.WideDeltas ? WideMinusOne : MinusOne;
        writer.Write(options.Custom ? 0 : x, options.Custom ? 1 : DeltaBits);
        writer.Write(0, 1); // Vertical displacement is zero.
        writer.Write((uint)length, SizeBits);
    }

    /// <summary>Builds a context in raster order from the glyph and reference diagonals.</summary>
    /// <param name="compact">Whether the compact template is used.</param>
    /// <param name="phase">The desired pattern phase.</param>
    /// <param name="x">The output column.</param>
    /// <param name="y">The output row.</param>
    /// <returns>The arithmetic context before the pixel is written.</returns>
    private static int Context(bool compact, int phase, int x, int y)
    {
        const int ShiftLeft = 2;
        var pixels = GlyphPixel(phase, x - (compact ? 1 : ShiftLeft), y - 1);
        pixels = (pixels << 1) | GlyphPixel(phase, x, y - 1);
        pixels = (pixels << 1) | GlyphPixel(phase, x + 1, y - 1);
        pixels = (pixels << 1) | GlyphPixel(phase, x - 1, y);
        ReadOnlySpan<sbyte> offsets = compact
            ? [0, -1, -1, 0, 0, 0, 1, 0, 0, 1, 1, 1]
            : [0, -ShiftLeft, 0, -1, 1, -1, -1, 0, 0, 0, 1, 0, -1, 1, 0, 1, 1, 1];
        for (var index = 0; index < offsets.Length; index += sizeof(ushort))
        {
            var referenceX = x + offsets[index] + 1;
            var referenceY = y + offsets[index + 1];
            pixels = (pixels << 1) | ((uint)referenceX < OriginalSide && referenceY == referenceX ? 1 : 0);
        }

        return pixels;
    }
}
