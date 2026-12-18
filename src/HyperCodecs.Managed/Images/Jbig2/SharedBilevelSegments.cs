// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Writes T.88 segments with distinct numbers for a page and its optional global dictionary.</summary>
internal static class SharedBilevelSegments
{
    /// <summary>The fixed header length for a text region referring to the global dictionary.</summary>
    internal const int TextHeaderLength = Jbig2Encoder.SegmentHeaderLength + 1;

    /// <summary>The only segment in the global stream.</summary>
    private const byte DictionaryNumber = 1;

    /// <summary>The optional refinements dictionary, which refers to the base dictionary.</summary>
    private const byte RefinedDictionaryNumber = DictionaryNumber + 1;

    /// <summary>The first local segment number, which cannot collide with the global dictionary.</summary>
    private const uint PageInformationNumber = DictionaryNumber + 1;

    /// <summary>The number of the optional local bitmap region.</summary>
    private const uint RegionNumber = PageInformationNumber + 1;

    /// <summary>The segment header and metadata of a complete page information segment.</summary>
    private const int PageLength = Jbig2Encoder.SegmentHeaderLength + Jbig2Encoder.PageInformationLength;

    /// <summary>Writes the retained page-zero dictionary to the globals writer.</summary>
    /// <param name="destination">The separate globals writer.</param>
    /// <param name="payload">The complete dictionary data.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    internal static void WriteGlobal(IBufferWriter<byte> destination, ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const int Length = Jbig2Encoder.SegmentHeaderLength;
        Jbig2Encoder.WriteSegment(destination.GetSpan(Length), DictionaryNumber, SegmentPayloads.SymbolDictionary, 0, (uint)payload.Length, [], 1);
        destination.Advance(Length);
        Jbig2Encoder.WritePayload(payload, destination, cancellationToken);
    }

    /// <summary>Writes the base dictionary followed by any dictionary of refined glyphs.</summary>
    /// <param name="destination">The separate globals stream.</param>
    /// <param name="payload">The base and optional refinement dictionary bodies.</param>
    /// <param name="token">Cancels writing.</param>
    internal static void WriteDictionaries(IBufferWriter<byte> destination, scoped SharedDictionaryPayload payload, CancellationToken token)
    {
        WriteGlobal(destination, payload.Originals, token);
        if (payload.Refinements.IsEmpty)
        {
            return;
        }

        const byte KeepBothDictionaries = 3;
        Jbig2Encoder.WriteSegment(
            destination.GetSpan(TextHeaderLength),
            RefinedDictionaryNumber,
            SegmentPayloads.SymbolDictionary,
            0,
            (uint)payload.Refinements.Length,
            [DictionaryNumber],
            KeepBothDictionaries);
        destination.Advance(TextHeaderLength);
        Jbig2Encoder.WritePayload(payload.Refinements, destination, token);
    }

    /// <summary>Writes a page with an optional immediate text region.</summary>
    /// <param name="page">The page size and destination.</param>
    /// <param name="text">The coded text payload, empty for a white page.</param>
    /// <param name="lossless">Whether this page preserves its original samples.</param>
    /// <param name="refinedDictionary">Whether this page shares a two-dictionary globals stream.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    internal static void WriteTextPage(in Jbig2BilevelPage page, ReadOnlySpan<byte> text, bool lossless, bool refinedDictionary, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var destination = page.Destination;
        var length = text.IsEmpty ? PageLength : PageLength + TextHeaderLength;
        var prefix = destination.GetSpan(length);
        var offset = refinedDictionary ? 1U : 0U;
        Jbig2Encoder.WritePageInformation(prefix, PageInformationNumber + offset, page.Size, lossless);
        if (!text.IsEmpty)
        {
            var type = lossless ? SegmentPayloads.LosslessText : SegmentPayloads.ImmediateText;
            var dictionary = refinedDictionary ? RefinedDictionaryNumber : DictionaryNumber;
            Jbig2Encoder.WriteSegment(prefix[PageLength..], RegionNumber + offset, type, 1, (uint)text.Length, [dictionary], 0);
        }

        destination.Advance(length);
        Jbig2Encoder.WritePayload(text, destination, cancellationToken);
    }

    /// <summary>Writes a generic region whose local segment numbers remain valid with the shared globals.</summary>
    /// <param name="page">The page size and destination.</param>
    /// <param name="payload">The complete generic region data, including adaptive coordinates for arithmetic coding.</param>
    /// <param name="flags">The generic region coding flags.</param>
    /// <param name="refinedDictionary">Whether this page shares a two-dictionary globals stream.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    internal static void WriteGenericPage(in Jbig2BilevelPage page, ReadOnlySpan<byte> payload, byte flags, bool refinedDictionary, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const int Length = PageLength + Jbig2Encoder.GenericSegmentPrefixLength;
        var destination = page.Destination;
        var prefix = destination.GetSpan(Length);
        var offset = refinedDictionary ? 1U : 0U;
        Jbig2Encoder.WritePageInformation(prefix, PageInformationNumber + offset, page.Size, lossless: true);
        Jbig2Encoder.WriteGenericHeader(prefix[PageLength..], RegionNumber + offset, page.Size, (uint)payload.Length, flags);
        destination.Advance(Length);
        Jbig2Encoder.WritePayload(payload, destination, cancellationToken);
    }
}
