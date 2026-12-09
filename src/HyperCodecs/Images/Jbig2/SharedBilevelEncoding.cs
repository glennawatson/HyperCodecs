// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Writes independent PDF image streams referring to a single T.88 symbol dictionary.</summary>
internal static class SharedBilevelEncoding
{
    /// <summary>Encodes all supplied pages after validating their sources and destinations.</summary>
    /// <param name="pages">The packed PDF images and their output writers.</param>
    /// <param name="globals">The destination of the shared symbol dictionary.</param>
    /// <param name="selectSmallest">Whether to compare a shared dictionary with independent generic regions.</param>
    /// <param name="maximumDifferentPixels">The allowed difference per glyph, or zero to preserve every pixel.</param>
    /// <param name="cancellationToken">Cancels scanning, compression or output.</param>
    /// <returns>The dictionary use and fidelity of the written batch.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jbig2BilevelEncoding Encode(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        IBufferWriter<byte> globals,
        bool selectSmallest,
        int maximumDifferentPixels,
        CancellationToken cancellationToken) =>
        Encode(pages, globals, selectSmallest, maximumDifferentPixels, SharedBilevelRefinement.None, cancellationToken);

    /// <summary>Encodes independent or shared PDF image streams.</summary>
    /// <param name="pages">The packed bilevel source and destination for each page.</param>
    /// <param name="globals">The destination for the optional shared dictionary.</param>
    /// <param name="selectSmallest">Whether to choose between independent and shared coding.</param>
    /// <param name="maximumDifferentPixels">The greatest allowed difference between a glyph and its representative.</param>
    /// <param name="refinement">Whether and where to retain substituted bitmaps as lossless refinements.</param>
    /// <param name="cancellationToken">Cancels compression or output.</param>
    /// <returns>The selected encoding and fidelity.</returns>
    internal static Jbig2BilevelEncoding Encode(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        IBufferWriter<byte> globals,
        bool selectSmallest,
        int maximumDifferentPixels,
        SharedBilevelRefinement refinement,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(globals);
        cancellationToken.ThrowIfCancellationRequested();
        var (maximum, allSupportText) = Validate(pages, globals, cancellationToken);

        // Readers need the complete text-region bitmap. Larger images use packed generic regions.
        if (maximum == 0 || (!selectSmallest && !allSupportText))
        {
            if (selectSmallest)
            {
                SmallestBilevelEncoding.WriteIndependent(pages, cancellationToken);
            }
            else
            {
                WriteIndependent(pages, cancellationToken);
            }

            return Jbig2BilevelEncoding.Independent;
        }

        return EncodeShared(pages, new(globals, selectSmallest, maximumDifferentPixels, refinement), maximum, cancellationToken);
    }

    /// <summary>Checks whether the decoded text region fits the raster range of the managed reader.</summary>
    /// <param name="size">The validated positive page dimensions.</param>
    /// <returns>True if a shared text region can represent the complete page.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool SupportsText(ImageSize size) => size.Width <= int.MaxValue / ImageSize.PixelBytes / size.Height;

    /// <summary>Checks each source before writing, and determines the largest page scratch rental.</summary>
    /// <param name="pages">The packed sources.</param>
    /// <param name="globals">The destination that must not alias a page writer.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>The largest eligible packed page length and whether all pages can use text coding.</returns>
    /// <exception cref="ArgumentException">A page writer also receives the globals.</exception>
    private static PageCapacity Validate(ReadOnlySpan<Jbig2BilevelPage> pages, IBufferWriter<byte> globals, CancellationToken cancellationToken)
    {
        var maximum = 0;
        var shared = true;
        foreach (ref readonly var page in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(page.Destination);
            if (ReferenceEquals(page.Destination, globals))
            {
                throw new ArgumentException("The page and global segments need different output writers.", nameof(pages));
            }

            var size = page.Size;
            var length = new CcittFaxOptions(size, CcittFaxCompression.Group4, false).PackedByteCount;
            ArgumentOutOfRangeException.ThrowIfNotEqual(page.Pixels.Length, length, nameof(pages));
            if (SupportsText(size))
            {
                maximum = Math.Max(maximum, length);
            }
            else
            {
                shared = false;
            }
        }

        return new(maximum, shared);
    }

    /// <summary>Writes embedded doubly modified read pages when a shared text region cannot represent the input.</summary>
    /// <param name="pages">The validated inputs.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void WriteIndependent(ReadOnlySpan<Jbig2BilevelPage> pages, CancellationToken cancellationToken)
    {
        foreach (ref readonly var page in pages)
        {
            Jbig2Encoder.EncodeEmbedded(page.Pixels.Span, page.Size, page.Destination, cancellationToken);
        }
    }

    /// <summary>Collects exact connected symbols and writes the global and local streams.</summary>
    /// <param name="pages">The validated packed inputs and outputs.</param>
    /// <param name="output">The global output and selection mode.</param>
    /// <param name="maximum">The length of the largest packed input.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The dictionary use and fidelity of the written batch.</returns>
    private static Jbig2BilevelEncoding EncodeShared(ReadOnlySpan<Jbig2BilevelPage> pages, SharedOutput output, int maximum, CancellationToken cancellationToken)
    {
        const int LocalPageCount = 32;
        Span<int> localEnds = stackalloc int[LocalPageCount];
        scoped DictionaryScratch<int> ends = new(localEnds);
        scoped DictionaryScratch<SharedSymbolInstance> instances = default;
        scoped SharedSymbolAtlas atlas = new(Jbig2HuffmanWriter.ScratchLength);
        Span<byte> scratch = stackalloc byte[Jbig2HuffmanWriter.ScratchLength];
        scoped Jbig2HuffmanWriter writer = new(scratch);
        try
        {
            Collect(pages, maximum, ref ends, ref instances, ref atlas, cancellationToken);
            return WriteStreams(pages, output, ends.Values, instances.Values, ref atlas, ref writer, cancellationToken);
        }
        finally
        {
            writer.Release();
            atlas.Release();
            instances.Release();
            ends.Release();
        }
    }

    /// <summary>Collects the packed glyphs and records the instance range of each input page.</summary>
    /// <param name="pages">The original white-one sources.</param>
    /// <param name="maximum">The size of the greatest packed source.</param>
    /// <param name="ends">The exclusive ending instance index of every page.</param>
    /// <param name="instances">The retained symbol positions.</param>
    /// <param name="atlas">The map of exact glyphs across all pages.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    private static void Collect(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        int maximum,
        scoped ref DictionaryScratch<int> ends,
        scoped ref DictionaryScratch<SharedSymbolInstance> instances,
        scoped ref SharedSymbolAtlas atlas,
        CancellationToken cancellationToken)
    {
        byte[]? rental = null;
        try
        {
            foreach (ref readonly var page in pages)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!SupportsText(page.Size))
                {
                    ends.Add(instances.Count);
                    continue;
                }

                var stride = BilevelBitmap.GetStride(page.Size.Width);
                var source = page.Pixels.Span;
                var first = FirstDifferentRow(source, page.Size, stride, byte.MaxValue, cancellationToken);
                if (first < page.Size.Height)
                {
                    source = source[(first * stride)..];
                    var bitmap = (rental ??= ArrayPool<byte>.Shared.Rent(maximum)).AsSpan(0, source.Length);
                    CollectInk(source, bitmap, page.Size, first, ref atlas, ref instances, cancellationToken);
                }

                ends.Add(instances.Count);
            }
        }
        finally
        {
            if (rental is not null)
            {
                ArrayPool<byte>.Shared.Return(rental);
            }
        }
    }

    /// <summary>Collects a solid page as one glyph without walking and rebuilding every row run.</summary>
    /// <param name="source">The packed PDF samples from the first marked row.</param>
    /// <param name="scratch">The writable bitmap for collection or solid glyph materialization.</param>
    /// <param name="size">The full page dimensions.</param>
    /// <param name="first">The first row containing visible ink.</param>
    /// <param name="atlas">The shared dictionary of exact glyphs.</param>
    /// <param name="instances">The output placements.</param>
    /// <param name="cancellationToken">Cancels scanning or collection.</param>
    private static void CollectInk(
        ReadOnlySpan<byte> source,
        scoped Span<byte> scratch,
        ImageSize size,
        int first,
        scoped ref SharedSymbolAtlas atlas,
        scoped ref DictionaryScratch<SharedSymbolInstance> instances,
        CancellationToken cancellationToken)
    {
        var stride = BilevelBitmap.GetStride(size.Width);
        if (first == 0 && FirstDifferentRow(source, size, stride, 0, cancellationToken) == size.Height)
        {
            instances.Add(new(0, 0, atlas.InternSolid(size, scratch, cancellationToken)));
            return;
        }

        source.CopyTo(scratch);
        ConnectedSymbols.Collect(scratch, size, first, ref atlas, ref instances, cancellationToken);
    }

    /// <summary>Finds the first row containing a visible sample of a different shade.</summary>
    /// <param name="source">The original white-one PDF samples.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="stride">The row length including padding.</param>
    /// <param name="shade">The byte representing eight samples of the same shade.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <returns>The first differing row, or the image height if it is uniform.</returns>
    private static int FirstDifferentRow(ReadOnlySpan<byte> source, ImageSize size, int stride, byte shade, CancellationToken cancellationToken)
    {
        const int ChunkBytes = 64 * 1024;
        for (var offset = 0; offset < source.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(ChunkBytes, source.Length - offset);
            var different = source.Slice(offset, length).IndexOfAnyExcept(shade);
            if (different >= 0)
            {
                return FirstVisibleDifference(source, size, stride, (offset + different) / stride, shade, cancellationToken);
            }

            offset += length;
        }

        return size.Height;
    }

    /// <summary>Ignores padding when finding the first row containing a different shade.</summary>
    /// <param name="source">The original white-one PDF samples.</param>
    /// <param name="size">The visible geometry.</param>
    /// <param name="stride">The row length including padding.</param>
    /// <param name="start">The first row containing a different bit.</param>
    /// <param name="shade">The byte representing eight samples of the same shade.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <returns>The first differing row or the image height.</returns>
    private static int FirstVisibleDifference(ReadOnlySpan<byte> source, ImageSize size, int stride, int start, byte shade, CancellationToken cancellationToken)
    {
        const int Bits = PackedRegionRows.BytePixels;
        var visible = (byte)(byte.MaxValue << (-size.Width & (Bits - 1)));
        for (var row = start; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var samples = source.Slice(row * stride, stride);
            if (((samples[^1] ^ shade) & visible) != 0 || samples[..^1].ContainsAnyExcept(shade))
            {
                return row;
            }
        }

        return size.Height;
    }

    /// <summary>Writes the global dictionary and each page scoped to the referenced global segment.</summary>
    /// <param name="pages">The metadata and outputs of each embedded image.</param>
    /// <param name="output">The dictionary output and selection mode.</param>
    /// <param name="ends">The exclusive glyph instance range end for each page.</param>
    /// <param name="instances">The positions of all collected symbols.</param>
    /// <param name="atlas">The unique glyph bitmaps.</param>
    /// <param name="writer">Reusable segment payload staging.</param>
    /// <param name="cancellationToken">Cancels serialization.</param>
    /// <returns>The dictionary use and fidelity of the written batch.</returns>
    private static Jbig2BilevelEncoding WriteStreams(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        SharedOutput output,
        scoped ReadOnlySpan<int> ends,
        scoped ReadOnlySpan<SharedSymbolInstance> instances,
        scoped ref SharedSymbolAtlas atlas,
        scoped ref Jbig2HuffmanWriter writer,
        CancellationToken cancellationToken)
    {
        int[]? rental = null;
        GlyphReplacement[]? aliasRental = null;
        scoped DictionaryScratch<SharedSymbol> retained = default;
        try
        {
            var count = atlas.Symbols.Length;
            var aliasCount = output.MaximumDifferentPixels == 0 ? 0 : count;
            scoped Span<GlyphReplacement> aliases = aliasCount <= HuffmanSymbolCodes.StackSymbols
                ? stackalloc GlyphReplacement[aliasCount]
                : (aliasRental = ArrayPool<GlyphReplacement>.Shared.Rent(aliasCount)).AsSpan(0, aliasCount);
            scoped Span<int> identifiers = count <= HuffmanSymbolCodes.StackSymbols ? stackalloc int[count] : (rental = ArrayPool<int>.Shared.Rent(count)).AsSpan(0, count);
            if (!aliases.IsEmpty)
            {
                LossyGlyphs.Merge(atlas.Symbols, atlas.Bitmaps, instances, output.MaximumDifferentPixels, aliases, ref retained, cancellationToken);
            }

            var merged = retained.Count > 0;
            scoped var exported = merged ? retained.Values : atlas.Symbols;
            scoped ReadOnlySpan<GlyphReplacement> changes = merged ? aliases : [];
            WriteDictionary(atlas.Bitmaps, exported, changes, identifiers, ref writer, cancellationToken);
            var layout = new BilevelSymbolLayout(ends, instances, atlas.Symbols, identifiers, changes, exported, atlas.Bitmaps)
            {
                RefineSubstitutions = output.Refinement == SharedBilevelRefinement.Text,
            };
            return WriteLayout(pages, output, layout, identifiers, ref writer, cancellationToken);
        }
        finally
        {
            retained.Release();
            if (aliasRental is not null)
            {
                ArrayPool<GlyphReplacement>.Shared.Return(aliasRental);
            }

            if (rental is not null)
            {
                ArrayPool<int>.Shared.Return(rental);
            }
        }
    }

    /// <summary>Writes the batch using the selected dictionary and refinement strategy.</summary>
    /// <param name="pages">The original page metadata and output sinks.</param>
    /// <param name="output">The globals writer and requested strategy.</param>
    /// <param name="layout">The placements and current dictionary mapping.</param>
    /// <param name="identifiers">The writable map used when exporting exact refinements.</param>
    /// <param name="writer">The finished base dictionary bytes.</param>
    /// <param name="token">Cancels candidate encoding or output.</param>
    /// <returns>The kind of encoding written.</returns>
    private static Jbig2BilevelEncoding WriteLayout(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        SharedOutput output,
        scoped BilevelSymbolLayout layout,
        scoped Span<int> identifiers,
        scoped ref Jbig2HuffmanWriter writer,
        CancellationToken token)
    {
        if (output.Refinement == SharedBilevelRefinement.Dictionary && layout.DictionaryCount < layout.Symbols.Length)
        {
            return WriteRefinedDictionaryPages(pages, output.Globals, layout, identifiers, writer.WrittenSpan, token);
        }

        return output.SelectSmallest
            ? SmallestBilevelEncoding.Write(pages, output.Globals, layout, new(writer.WrittenSpan, []), token)
            : WriteSharedPages(pages, output.Globals, layout, ref writer, token);
    }

    /// <summary>Writes a refined dictionary candidate before selecting the smallest lossless encoding.</summary>
    /// <param name="pages">The original page metadata and output sinks.</param>
    /// <param name="globals">The separate globals stream.</param>
    /// <param name="layout">The glyphs and their current representative identifiers.</param>
    /// <param name="identifiers">The writable mapping from discovery order to transmitted IDs.</param>
    /// <param name="dictionary">The base dictionary payload.</param>
    /// <param name="token">Cancels refinement coding or output.</param>
    /// <returns>Whether the selected encoding uses shared dictionaries.</returns>
    private static Jbig2BilevelEncoding WriteRefinedDictionaryPages(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        IBufferWriter<byte> globals,
        scoped BilevelSymbolLayout layout,
        scoped Span<int> identifiers,
        scoped ReadOnlySpan<byte> dictionary,
        CancellationToken token)
    {
        var refinements = new FaxPayloadStorage(Jbig2HuffmanWriter.ScratchLength);
        try
        {
            RefinedSymbolDictionaryWriter.Write(layout, identifiers, ref refinements, token);
            return SmallestBilevelEncoding.Write(pages, globals, layout.UseExactDictionary(), new(dictionary, refinements.WrittenSpan), token);
        }
        finally
        {
            refinements.Release();
        }
    }

    /// <summary>Writes the retained dictionary and resolves transmitted IDs for substituted symbols.</summary>
    /// <param name="bitmaps">The shared arena holding each exact bitmap.</param>
    /// <param name="exported">The selected dictionary entries.</param>
    /// <param name="changes">The compact IDs and markers when the dictionary was merged.</param>
    /// <param name="identifiers">Receives transmitted IDs in source order.</param>
    /// <param name="writer">The dictionary segment output.</param>
    /// <param name="cancellationToken">Cancels writing or mapping.</param>
    private static void WriteDictionary(
        scoped ReadOnlySpan<byte> bitmaps,
        scoped ReadOnlySpan<SharedSymbol> exported,
        scoped ReadOnlySpan<GlyphReplacement> changes,
        scoped Span<int> identifiers,
        scoped ref Jbig2HuffmanWriter writer,
        CancellationToken cancellationToken)
    {
        if (identifiers.IsEmpty)
        {
            return;
        }

        SharedSymbolDictionaryWriter.Write(bitmaps, exported, identifiers[..exported.Length], ref writer, cancellationToken);
        if (!changes.IsEmpty)
        {
            LossyGlyphs.Resolve(changes, identifiers, exported.Length, cancellationToken);
        }
    }

    /// <summary>Writes the dictionary and lossless text pages without comparing alternatives.</summary>
    /// <param name="pages">The original page metadata and output sinks.</param>
    /// <param name="globals">The separate dictionary output.</param>
    /// <param name="layout">The symbol placements and transmitted dictionary order.</param>
    /// <param name="writer">The scratch holding the finished dictionary.</param>
    /// <param name="cancellationToken">Cancels output.</param>
    /// <returns>The dictionary use of the lossless batch.</returns>
    private static Jbig2BilevelEncoding WriteSharedPages(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        IBufferWriter<byte> globals,
        scoped BilevelSymbolLayout layout,
        scoped ref Jbig2HuffmanWriter writer,
        CancellationToken cancellationToken)
    {
        var writesGlobals = !layout.Identifiers.IsEmpty;
        if (writesGlobals)
        {
            SharedBilevelSegments.WriteGlobal(globals, writer.WrittenSpan, cancellationToken);
        }

        for (var index = 0; index < pages.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.Reset();
            var positions = layout.PageInstances(index);
            if (!positions.IsEmpty)
            {
                SharedTextWriter.Write(pages[index].Size, positions, layout, ref writer, cancellationToken);
            }

            SharedBilevelSegments.WriteTextPage(pages[index], writer.WrittenSpan, lossless: true, refinedDictionary: false, cancellationToken);
        }

        return writesGlobals ? Jbig2BilevelEncoding.SharedLossless : Jbig2BilevelEncoding.Independent;
    }

    /// <summary>The size of the largest eligible page and whether every page can be a text region.</summary>
    /// <param name="Maximum">The greatest packed length among pages that fit a text region.</param>
    /// <param name="AllSupportText">Whether every page fits a text region.</param>
    private readonly record struct PageCapacity(int Maximum, bool AllSupportText);

    /// <summary>The global segment output and the selection rule for the batch.</summary>
    /// <param name="Globals">The dictionary writer.</param>
    /// <param name="SelectSmallest">Whether to compare the complete encoded sizes.</param>
    /// <param name="MaximumDifferentPixels">The allowed difference between an original glyph and its representative.</param>
    /// <param name="Refinement">Whether and where to retain substituted bitmaps.</param>
    private readonly record struct SharedOutput(IBufferWriter<byte> Globals, bool SelectSmallest, int MaximumDifferentPixels, SharedBilevelRefinement Refinement);
}
