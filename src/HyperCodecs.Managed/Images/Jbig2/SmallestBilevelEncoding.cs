// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Selects PDF page segments based on the total size including a possible shared dictionary.</summary>
internal static class SmallestBilevelEncoding
{
    /// <summary>Compares complete encoded sizes before writing the dictionary and the selected pages.</summary>
    /// <param name="pages">The validated sources and destinations.</param>
    /// <param name="globals">The distinct globals writer.</param>
    /// <param name="layout">The page symbol placements and dictionary order.</param>
    /// <param name="dictionary">The finished shared dictionary data.</param>
    /// <param name="cancellationToken">Cancels compression or output.</param>
    /// <returns>The dictionary use and fidelity of the written pages.</returns>
    internal static Jbig2BilevelEncoding Write(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        IBufferWriter<byte> globals,
        scoped BilevelSymbolLayout layout,
        scoped SharedDictionaryPayload dictionary,
        CancellationToken cancellationToken)
    {
        const int LocalPageCount = 32;
        Span<PageCandidates> local = stackalloc PageCandidates[LocalPageCount];
        Span<byte> staging = stackalloc byte[Jbig2HuffmanWriter.ScratchLength];
        scoped DictionaryScratch<PageCandidates> candidates = new(local);
        scoped RetainedBilevelPayloads payloads = default;
        scoped Jbig2HuffmanWriter writer = new(staging);
        try
        {
            var useGlobals = EncodeCandidates(pages, layout, dictionary.Length, ref writer, ref payloads, ref candidates, cancellationToken);
            if (useGlobals)
            {
                SharedBilevelSegments.WriteDictionaries(globals, dictionary, cancellationToken);
            }

            var selection = new DictionarySelection(useGlobals, useGlobals && !dictionary.Refinements.IsEmpty);
            var lossless = WritePages(pages, layout, candidates.Values, ref payloads, selection, cancellationToken);
            if (!useGlobals)
            {
                return Jbig2BilevelEncoding.Independent;
            }

            return lossless ? Jbig2BilevelEncoding.SharedLossless : Jbig2BilevelEncoding.SharedLossy;
        }
        finally
        {
            writer.Release();
            payloads.Release();
            candidates.Release();
        }
    }

    /// <summary>Writes the smaller independent representation when none of the pages can use a text region.</summary>
    /// <param name="pages">The validated packed sources and destinations.</param>
    /// <param name="token">Cancels encoding or output.</param>
    internal static void WriteIndependent(ReadOnlySpan<Jbig2BilevelPage> pages, CancellationToken token)
    {
        var modifiedModifiedRead = new FaxPayloadStorage(Jbig2HuffmanWriter.ScratchLength);
        var arithmetic = new FaxPayloadStorage(Jbig2HuffmanWriter.ScratchLength);
        try
        {
            foreach (ref readonly var page in pages)
            {
                _ = TryEncodeIndependent(page, long.MaxValue, ref modifiedModifiedRead, ref arithmetic, out var flags, token);
                var payload = flags == SegmentPayloads.ModifiedModifiedReadFlag ? modifiedModifiedRead.WrittenSpan : arithmetic.WrittenSpan;
                SharedBilevelSegments.WriteGenericPage(page, payload, flags, false, token);
            }
        }
        finally
        {
            modifiedModifiedRead.Release();
            arithmetic.Release();
        }
    }

    /// <summary>Compares independent and text representations, retaining only viable options.</summary>
    /// <param name="pages">The packed white-one sources.</param>
    /// <param name="layout">The dictionary and symbol positions.</param>
    /// <param name="dictionaryCost">The complete dictionary length including its segment header.</param>
    /// <param name="writer">Reusable Huffman segment storage.</param>
    /// <param name="payloads">Storage retaining the applicable payloads.</param>
    /// <param name="candidates">The alternate output spans for each page.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>Whether the combined savings pay for the dictionary.</returns>
    private static bool EncodeCandidates(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        scoped BilevelSymbolLayout layout,
        long dictionaryCost,
        scoped ref Jbig2HuffmanWriter writer,
        scoped ref RetainedBilevelPayloads payloads,
        scoped ref DictionaryScratch<PageCandidates> candidates,
        CancellationToken cancellationToken)
    {
        long savings = 0;
        var modifiedModifiedRead = new FaxPayloadStorage(Jbig2HuffmanWriter.ScratchLength);
        var arithmetic = new FaxPayloadStorage(Jbig2HuffmanWriter.ScratchLength);
        try
        {
            for (var index = 0; index < pages.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ref readonly var page = ref pages[index];
                var instances = layout.PageInstances(index);
                if (instances.IsEmpty && SharedBilevelEncoding.SupportsText(page.Size))
                {
                    candidates.Add(default);
                    continue;
                }

                writer.Reset();
                if (!instances.IsEmpty)
                {
                    SharedTextWriter.Write(page.Size, instances, layout, ref writer, cancellationToken);
                }

                var remainingCost = Math.Max(0, dictionaryCost - savings);
                var result = EncodeCandidate(page, writer.WrittenSpan, remainingCost, ref modifiedModifiedRead, ref arithmetic, ref payloads, cancellationToken);
                candidates.Add(result.Candidates);
                savings += result.Savings;
            }

            return savings > dictionaryCost;
        }
        finally
        {
            modifiedModifiedRead.Release();
            arithmetic.Release();
        }
    }

    /// <summary>Stops the independent trials when this page alone would pay for the remaining dictionary cost.</summary>
    /// <param name="page">The original packed page.</param>
    /// <param name="text">The text candidate, if available.</param>
    /// <param name="remainingCost">The dictionary cost not covered by earlier pages.</param>
    /// <param name="modifiedModifiedRead">Reusable doubly modified read candidate storage.</param>
    /// <param name="arithmetic">Reusable arithmetic candidate storage.</param>
    /// <param name="payloads">The storage for retained candidates.</param>
    /// <param name="cancellationToken">Cancels compression.</param>
    /// <returns>The remaining valid choices and a lower bound on their savings.</returns>
    private static CandidateSavings EncodeCandidate(
        in Jbig2BilevelPage page,
        scoped ReadOnlySpan<byte> text,
        long remainingCost,
        scoped ref FaxPayloadStorage modifiedModifiedRead,
        scoped ref FaxPayloadStorage arithmetic,
        scoped ref RetainedBilevelPayloads payloads,
        CancellationToken cancellationToken)
    {
        // Page information is identical. Only the bitmap segment headers and their payloads differ.
        var equalLength = (long)text.Length + SharedBilevelSegments.TextHeaderLength - Jbig2Encoder.GenericSegmentPrefixLength;
        var limit = text.IsEmpty ? long.MaxValue : equalLength + remainingCost;
        if (!TryEncodeIndependent(page, limit, ref modifiedModifiedRead, ref arithmetic, out var flags, cancellationToken))
        {
            // Neither unfinished generic region can win, even if no other page shares the dictionary.
            return new(new(default, payloads.Add(text), 0), remainingCost + 1);
        }

        var independent = payloads.Add(flags == SegmentPayloads.ModifiedModifiedReadFlag ? modifiedModifiedRead.WrittenSpan : arithmetic.WrittenSpan);
        var savings = independent.Length - equalLength;
        return !text.IsEmpty && savings > 0
            ? new(new(independent, payloads.Add(text), flags), savings)
            : new(new(independent, default, flags), 0);
    }

    /// <summary>Tries both generic encodings, stopping arithmetic once it cannot beat doubly modified read or text.</summary>
    /// <param name="page">The original packed page.</param>
    /// <param name="limit">The largest useful independent payload.</param>
    /// <param name="modifiedModifiedRead">Reusable doubly modified read candidate storage.</param>
    /// <param name="arithmetic">Reusable arithmetic candidate storage.</param>
    /// <param name="flags">The generic coding flags for the selected payload.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>Whether an independent candidate fits the given limit.</returns>
    private static bool TryEncodeIndependent(
        in Jbig2BilevelPage page,
        long limit,
        scoped ref FaxPayloadStorage modifiedModifiedRead,
        scoped ref FaxPayloadStorage arithmetic,
        out byte flags,
        CancellationToken token)
    {
        modifiedModifiedRead.Reset();
        var pixels = page.Pixels.Span;
        var modifiedModifiedReadFits = CcittGroup4Encoder.TryEncodeAtMost(pixels, page.Size, false, new FaxPayloadWriter(ref modifiedModifiedRead), limit, token);
        var arithmeticLimit = modifiedModifiedReadFits ? modifiedModifiedRead.WrittenSpan.Length - 1L : limit;
        arithmetic.Reset();
        if (Jbig2Encoder.TryEncodeArithmeticPayload(pixels, page.Size, ref arithmetic, arithmeticLimit, token))
        {
            flags = GenericArithmeticRows.TypicalPrediction;
            return true;
        }

        flags = SegmentPayloads.ModifiedModifiedReadFlag;
        return modifiedModifiedReadFits;
    }

    /// <summary>Writes each selected page while keeping nonreferencing generic pages compatible with the globals.</summary>
    /// <param name="pages">The original page metadata and destinations.</param>
    /// <param name="layout">The glyph assignments for the selected text pages.</param>
    /// <param name="candidates">The retained candidates in page order.</param>
    /// <param name="payloads">The backing bytes of both encodings.</param>
    /// <param name="selection">Which dictionaries and text candidates to write.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>True if every emitted page preserves its original samples.</returns>
    private static bool WritePages(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        scoped BilevelSymbolLayout layout,
        scoped ReadOnlySpan<PageCandidates> candidates,
        scoped ref RetainedBilevelPayloads payloads,
        DictionarySelection selection,
        CancellationToken cancellationToken)
    {
        var allLossless = true;
        byte[]? scratch = null;
        try
        {
            for (var index = 0; index < pages.Length; index++)
            {
                ref readonly var page = ref pages[index];
                ref readonly var candidate = ref candidates[index];
                if (candidate.Independent.Length == 0 || (selection.UseGlobals && candidate.Text.Length != 0))
                {
                    var lossless = SelectedBilevelPixels.Preserves(page, layout, index, ref scratch, cancellationToken);
                    SharedBilevelSegments.WriteTextPage(page, payloads.Read(candidate.Text), lossless, selection.Refined, cancellationToken);
                    allLossless &= lossless;
                }
                else
                {
                    SharedBilevelSegments.WriteGenericPage(page, payloads.Read(candidate.Independent), candidate.Flags, selection.Refined, cancellationToken);
                }
            }
        }
        finally
        {
            if (scratch is not null)
            {
                ArrayPool<byte>.Shared.Return(scratch);
            }
        }

        return allLossless;
    }

    /// <summary>The available encodings of a page; both are absent when its page information is sufficient.</summary>
    /// <param name="Independent">The independently coded payload.</param>
    /// <param name="Text">The payload referring to the shared dictionary, if shorter.</param>
    /// <param name="Flags">The generic region coding flags.</param>
    private readonly record struct PageCandidates(RetainedPayload Independent, RetainedPayload Text, byte Flags);

    /// <summary>The retained encodings and the proven savings from choosing text.</summary>
    /// <param name="Candidates">The available encodings.</param>
    /// <param name="Savings">The number of bytes saved, or a lower bound sufficient to choose text.</param>
    private readonly record struct CandidateSavings(PageCandidates Candidates, long Savings);

    /// <summary>The dictionaries available to the selected pages.</summary>
    /// <param name="UseGlobals">Whether the base dictionary and text regions are used.</param>
    /// <param name="Refined">Whether a second refinement dictionary will also be written.</param>
    private readonly record struct DictionarySelection(bool UseGlobals, bool Refined);
}
