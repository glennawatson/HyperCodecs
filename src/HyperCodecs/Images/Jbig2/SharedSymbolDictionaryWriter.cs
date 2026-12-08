// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Writes a directly coded Huffman symbol dictionary using T.88 §6.5 and §7.4.2.</summary>
internal static class SharedSymbolDictionaryWriter
{
    /// <summary>Creates the transmitted symbol order and places every glyph into its height class.</summary>
    /// <param name="bitmaps">The storage for the exact glyph bitmaps.</param>
    /// <param name="symbols">The glyphs to export.</param>
    /// <param name="identifiers">Receives the transmitted ID for each retained glyph.</param>
    /// <param name="writer">The reusable byte-aligned segment writer.</param>
    /// <param name="cancellationToken">Cancels preparation or writing.</param>
    internal static void Write(
        scoped ReadOnlySpan<byte> bitmaps,
        scoped ReadOnlySpan<SharedSymbol> symbols,
        scoped Span<int> identifiers,
        scoped ref Jbig2HuffmanWriter writer,
        CancellationToken cancellationToken)
    {
        DictionaryScratch<SymbolOrder> order = default;
        var collective = new FaxPayloadStorage(Jbig2HuffmanWriter.ScratchLength);
        var compressed = new FaxPayloadStorage(Jbig2HuffmanWriter.ScratchLength);
        try
        {
            Sort(symbols, ref order, identifiers, cancellationToken);
            WriteHeader(identifiers.Length, ref writer);
            WriteClasses(bitmaps, symbols, order.Values, ref collective, ref compressed, ref writer, cancellationToken);
            StandardHuffmanTables.TableB1.WriteStandard(ref writer, 0);
            StandardHuffmanTables.TableB1.WriteStandard(ref writer, identifiers.Length);
            writer.Align();
        }
        finally
        {
            order.Release();
            collective.Release();
            compressed.Release();
        }
    }

    /// <summary>Assigns increasing IDs by height, width and discovery order.</summary>
    /// <param name="symbols">The discovered symbol metadata.</param>
    /// <param name="order">The scratch to hold the transmission order.</param>
    /// <param name="identifiers">Receives a mapping from discovery to transmission.</param>
    /// <param name="cancellationToken">Cancels reordering.</param>
    private static void Sort(scoped ReadOnlySpan<SharedSymbol> symbols, scoped ref DictionaryScratch<SymbolOrder> order, scoped Span<int> identifiers, CancellationToken cancellationToken)
    {
        for (var index = 0; index < symbols.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            order.Add(new(symbols[index].Size, index));
        }

        order.Written.Sort(Compare);
        for (var index = 0; index < identifiers.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            identifiers[order.Values[index].Identifier] = index;
        }
    }

    /// <summary>Compares two symbols in height-class transmission order.</summary>
    /// <param name="left">The first symbol.</param>
    /// <param name="right">The second symbol.</param>
    /// <returns>The relative order of the symbols.</returns>
    private static int Compare(SymbolOrder left, SymbolOrder right)
    {
        var height = left.Size.Height.CompareTo(right.Size.Height);
        if (height != 0)
        {
            return height;
        }

        var width = left.Size.Width.CompareTo(right.Size.Width);
        return width != 0 ? width : left.Identifier.CompareTo(right.Identifier);
    }

    /// <summary>Writes flags and counts for one dictionary exporting all its new symbols.</summary>
    /// <param name="count">The number of new and exported bitmaps.</param>
    /// <param name="writer">The writer at the start of the segment.</param>
    private static void WriteHeader(int count, scoped ref Jbig2HuffmanWriter writer)
    {
        const ushort HuffmanHeightTableB5 = 0x0005;
        Span<byte> header = stackalloc byte[sizeof(ushort) + sizeof(uint) + sizeof(uint)];
        BinaryPrimitives.WriteUInt16BigEndian(header, HuffmanHeightTableB5);
        BinaryPrimitives.WriteUInt32BigEndian(header[sizeof(ushort)..], (uint)count);
        BinaryPrimitives.WriteUInt32BigEndian(header[(sizeof(ushort) + sizeof(uint))..], (uint)count);
        writer.WriteAligned(header);
    }

    /// <summary>Writes height classes with their collective bitmaps and monotonic width deltas.</summary>
    /// <param name="bitmaps">The original packed glyphs.</param>
    /// <param name="symbols">The references to the exported glyphs.</param>
    /// <param name="order">The sorted glyphs.</param>
    /// <param name="collective">Reusable raw bitmap scratch.</param>
    /// <param name="compressed">Reusable doubly modified read scratch.</param>
    /// <param name="writer">The writer after the dictionary header.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void WriteClasses(
        scoped ReadOnlySpan<byte> bitmaps,
        scoped ReadOnlySpan<SharedSymbol> symbols,
        scoped ReadOnlySpan<SymbolOrder> order,
        ref FaxPayloadStorage collective,
        ref FaxPayloadStorage compressed,
        scoped ref Jbig2HuffmanWriter writer,
        CancellationToken cancellationToken)
    {
        var previousHeight = 0;
        while (!order.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var height = order[0].Size.Height;
            StandardHuffmanTables.TableB5.WriteStandard(ref writer, height - previousHeight);
            var group = WriteWidths(order, height, ref writer, cancellationToken);
            var pixels = Draw(bitmaps, symbols, order[..group.Count], group.Size, ref collective, cancellationToken);
            WriteBitmap(pixels, group.Size, ref compressed, ref writer, cancellationToken);
            previousHeight = height;
            order = order[group.Count..];
        }
    }

    /// <summary>Writes width deltas, splitting a class if its combined width would overflow a decoder's raster.</summary>
    /// <param name="order">The remaining glyphs in transmission order.</param>
    /// <param name="height">The current class height.</param>
    /// <param name="writer">The writer after the delta height.</param>
    /// <param name="cancellationToken">Cancels width coding.</param>
    /// <returns>The count and size of the collective bitmap.</returns>
    private static HeightClass WriteWidths(scoped ReadOnlySpan<SymbolOrder> order, int height, scoped ref Jbig2HuffmanWriter writer, CancellationToken cancellationToken)
    {
        var maximum = int.MaxValue / ImageSize.PixelBytes / height;
        var count = 0;
        var width = 0;
        var previousWidth = 0;
        foreach (var symbol in order)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (symbol.Size.Height != height || symbol.Size.Width > maximum - width)
            {
                break;
            }

            StandardHuffmanTables.TableB2.WriteStandard(ref writer, symbol.Size.Width - previousWidth);
            previousWidth = symbol.Size.Width;
            width += previousWidth;
            count++;
        }

        StandardHuffmanTables.TableB2.WriteStandard(ref writer, null);
        return new(new(width, height), count);
    }

    /// <summary>Assembles the side-by-side collective bitmap from the individual glyphs.</summary>
    /// <param name="bitmaps">The original packed glyphs.</param>
    /// <param name="symbols">The references to the exported glyphs.</param>
    /// <param name="order">The glyphs of this class in wire order.</param>
    /// <param name="size">The dimensions of the complete class.</param>
    /// <param name="scratch">Reusable, contiguous storage for the result.</param>
    /// <param name="cancellationToken">Cancels packed-row composition.</param>
    /// <returns>The complete packed bitmap.</returns>
    private static ReadOnlySpan<byte> Draw(
        scoped ReadOnlySpan<byte> bitmaps,
        scoped ReadOnlySpan<SharedSymbol> symbols,
        scoped ReadOnlySpan<SymbolOrder> order,
        ImageSize size,
        ref FaxPayloadStorage scratch,
        CancellationToken cancellationToken)
    {
        var stride = BilevelBitmap.GetStride(size.Width);
        var pixels = scratch.GetSpan(stride * size.Height)[..(stride * size.Height)];
        pixels.Clear();
        var x = 0;
        foreach (var entry in order)
        {
            ref readonly var symbol = ref symbols[entry.Identifier];
            var source = bitmaps.Slice(symbol.Offset, symbol.Length);
            var sourceStride = BilevelBitmap.GetStride(symbol.Size.Width);
            for (var y = 0; y < size.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PackedRegionRows.Combine(source.Slice(y * sourceStride, sourceStride), pixels.Slice(y * stride, stride), 0, x, symbol.Size.Width, PackedRegionRows.Replace);
            }

            x += symbol.Size.Width;
        }

        return pixels;
    }

    /// <summary>Writes a doubly modified read collective bitmap, or raw rows with BMSIZE zero if those are smaller.</summary>
    /// <param name="pixels">The byte-aligned black-one raster.</param>
    /// <param name="size">The visible collective dimensions.</param>
    /// <param name="scratch">Reusable storage for the doubly modified read candidate.</param>
    /// <param name="writer">The writer after the final width delta.</param>
    /// <param name="cancellationToken">Cancels compression.</param>
    private static void WriteBitmap(scoped ReadOnlySpan<byte> pixels, ImageSize size, ref FaxPayloadStorage scratch, scoped ref Jbig2HuffmanWriter writer, CancellationToken cancellationToken)
    {
        scratch.Reset();
        var useModifiedModifiedRead = CcittGroup4Encoder.TryEncodeAtMost(pixels, size, true, new FaxPayloadWriter(ref scratch), pixels.Length - 1L, cancellationToken);
        var modifiedModifiedRead = scratch.WrittenSpan;
        StandardHuffmanTables.TableB1.WriteStandard(ref writer, useModifiedModifiedRead ? modifiedModifiedRead.Length : 0);
        writer.WriteAligned(useModifiedModifiedRead ? modifiedModifiedRead : pixels);
    }

    /// <summary>A glyph's sort key and original identifier.</summary>
    /// <param name="Size">The trimmed dimensions.</param>
    /// <param name="Identifier">The discovery order identifier.</param>
    private readonly record struct SymbolOrder(ImageSize Size, int Identifier);

    /// <summary>The collective bitmap and number of glyphs in the class.</summary>
    /// <param name="Size">The combined dimensions.</param>
    /// <param name="Count">The number of symbols.</param>
    private readonly record struct HeightClass(ImageSize Size, int Count);
}
