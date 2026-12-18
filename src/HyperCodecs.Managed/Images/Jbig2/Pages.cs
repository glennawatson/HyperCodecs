// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Locates page information and composes immediate generic regions.</summary>
internal static class Pages
{
    /// <summary>The page information payload's fixed byte count.</summary>
    private const int PageHeaderLength = 19;

    /// <summary>The page flags offset following four 32-bit fields.</summary>
    private const int FlagsOffset = 16;

    /// <summary>The mask selecting the initial pixel.</summary>
    private const byte DefaultPixel = 0x04;

    /// <summary>The offset of the two-bit external combination field.</summary>
    private const int CombinationShift = 3;

    /// <summary>The mask selecting the two-bit external combination field.</summary>
    private const byte CombinationMask = 0x03;

    /// <summary>The flag allowing direct regions to override the default operator.</summary>
    private const byte OverrideCombination = 0x40;

    /// <summary>The flag for a striped page.</summary>
    private const ushort Striped = 0x8000;

    /// <summary>The mask selecting the declared maximum stripe height.</summary>
    private const ushort StripeHeightMask = 0x7FFF;

    /// <summary>The marker for a page height determined by its last stripe.</summary>
    private const uint UnknownHeight = uint.MaxValue;

    /// <summary>The flag for extensions that cannot be ignored.</summary>
    private const uint RequiredExtension = 0x8000_0000;

    /// <summary>Finds the selected page information and resolves unknown heights using stripes.</summary>
    /// <param name="source">The JBIG2 bytes.</param>
    /// <param name="pageNumber">The one-based page association, or null to select the sole embedded page.</param>
    /// <param name="embedded">Whether the input contains bare segments instead of a standalone file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The selected association and its page information with resolved dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page number is zero or absent.</exception>
    /// <exception cref="InvalidDataException">The page header or its stripe markers are inconsistent.</exception>
    internal static Jbig2PageSelection Read(ReadOnlySpan<byte> source, uint? pageNumber, bool embedded, CancellationToken cancellationToken)
    {
        var association = pageNumber.GetValueOrDefault();
        var singlePage = pageNumber is null;
        if (!singlePage)
        {
            ArgumentOutOfRangeException.ThrowIfZero(association, nameof(pageNumber));
        }

        var reader = new Jbig2SegmentReader(source, embedded, cancellationToken);
        PageInformation? page = null;
        var stripeEnd = -1;
        var ended = false;
        var completedPages = 0U;
        while (reader.TryRead(out var segment, cancellationToken))
        {
            if (segment.Type == SegmentPayloads.EndOfPage)
            {
                completedPages++;
            }

            if (singlePage && segment.Type == SegmentPayloads.PageInformation)
            {
                association = SelectAssociation(association, segment.Page);
            }

            if (association == 0 || segment.Page != association)
            {
                continue;
            }

            var data = source.Slice(segment.DataOffset, segment.DataLength);
            ReadPageSegment(segment.Type, data, ref page, ref stripeEnd, ref ended);
        }

        VerifyPageCount(reader.DeclaredPageCount, completedPages);
        var information = RequirePage(page, pageNumber);
        return new(association, ResolveHeight(information, stripeEnd, ended || embedded));
    }

    /// <summary>Draws the selected page in segment order into the caller's output.</summary>
    /// <param name="sources">The JBIG2 page and shared streams.</param>
    /// <param name="pageNumber">The one-based page association.</param>
    /// <param name="embedded">Whether the input contains bare segments instead of a standalone file.</param>
    /// <param name="page">The resolved page information.</param>
    /// <param name="pixels">The caller's page buffer in its chosen representation.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void Draw(
        Jbig2Sources sources,
        uint pageNumber,
        bool embedded,
        PageInformation page,
        Jbig2PagePixels pixels,
        CancellationToken cancellationToken)
    {
        pixels.Prepare(page.Black, cancellationToken);
        var reader = new Jbig2SegmentReader(sources.Page, embedded, cancellationToken);
        AuxiliaryRegions auxiliary = default;
        SymbolStorage symbols = default;
        try
        {
            ReadGlobals(sources.Globals, ref symbols, cancellationToken);
            while (reader.TryRead(out var segment, cancellationToken))
            {
                if (segment.Page == pageNumber || segment.Page == 0)
                {
                    Process(segment, sources, page, ref pixels, ref auxiliary, ref symbols, cancellationToken);
                }
            }

            auxiliary.VerifyComplete();
            pixels.EnsureInitialized(cancellationToken);
        }
        finally
        {
            auxiliary.Release();
            symbols.Release();
        }
    }

    /// <summary>Checks that a standalone file contains the declared number of complete pages.</summary>
    /// <param name="declared">The optional file header count.</param>
    /// <param name="completed">The counted end-of-page segments.</param>
    /// <exception cref="InvalidDataException">The file's declared page count does not match its completed pages.</exception>
    private static void VerifyPageCount(uint? declared, uint completed)
    {
        if (declared is { } count && count != completed)
        {
            throw new InvalidDataException("The JBIG2 file does not contain its declared number of complete pages.");
        }
    }

    /// <summary>Records the only page association allowed in a PDF embedded image.</summary>
    /// <param name="association">The association already found, or zero before the first page.</param>
    /// <param name="current">The page association of the page information segment.</param>
    /// <returns>The sole association.</returns>
    /// <exception cref="InvalidDataException">The embedded image contains multiple pages.</exception>
    private static uint SelectAssociation(uint association, uint current)
    {
        if (association != 0 && association != current)
        {
            throw new InvalidDataException("The embedded JBIG2 image contains more than one page.");
        }

        return current;
    }

    /// <summary>Reports an absent page as invalid embedded data or an invalid explicit selection.</summary>
    /// <param name="page">The matched page, if found.</param>
    /// <param name="pageNumber">The caller's page number, or null for a single embedded image.</param>
    /// <returns>The selected page metadata.</returns>
    /// <exception cref="InvalidDataException">The single embedded image contains no page information.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The explicitly selected page does not exist.</exception>
    private static PageInformation RequirePage(PageInformation? page, uint? pageNumber)
    {
        if (page is { } value)
        {
            return value;
        }

        if (pageNumber is null)
        {
            throw new InvalidDataException("The embedded JBIG2 image contains no page information.");
        }

        throw new ArgumentOutOfRangeException(nameof(pageNumber), "The JBIG2 page is absent.");
    }

    /// <summary>Indexes embedded page-zero definitions before any page-local references.</summary>
    /// <param name="source">The separate shared segments.</param>
    /// <param name="symbols">The per-page dictionary and table registry.</param>
    /// <param name="cancellationToken">Cancels segment discovery.</param>
    /// <exception cref="InvalidDataException">A segment belongs to a page rather than the global stream.</exception>
    private static void ReadGlobals(ReadOnlySpan<byte> source, scoped ref SymbolStorage symbols, CancellationToken cancellationToken)
    {
        var reader = new Jbig2SegmentReader(source, embedded: true, cancellationToken);
        while (reader.TryRead(out var segment, cancellationToken))
        {
            if (segment.Page != 0)
            {
                throw new InvalidDataException("The shared JBIG2 stream contains a page-associated segment.");
            }

            if (segment.Type is SegmentPayloads.SymbolDictionary or SegmentPayloads.CodedTable or SegmentPayloads.PatternDictionary)
            {
                symbols.Register(segment, globalStream: true);
            }
            else if (segment.Type == SegmentPayloads.Extension)
            {
                ValidateExtension(source.Slice(segment.DataOffset, segment.DataLength));
            }
        }
    }

    /// <summary>Validates page information and stripe markers for the selected page.</summary>
    /// <param name="type">The segment type.</param>
    /// <param name="data">The bounded segment payload.</param>
    /// <param name="page">The page information once seen.</param>
    /// <param name="stripeEnd">The last stripe's final row, or -1 before the first stripe.</param>
    /// <param name="ended">Whether an end-of-page segment was seen.</param>
    /// <exception cref="InvalidDataException">Page segments are missing or occur in the wrong order.</exception>
    private static void ReadPageSegment(byte type, ReadOnlySpan<byte> data, ref PageInformation? page, ref int stripeEnd, ref bool ended)
    {
        if (ended)
        {
            throw new InvalidDataException("A segment follows the JBIG2 end-of-page marker.");
        }

        if (type == SegmentPayloads.PageInformation)
        {
            if (page is not null)
            {
                throw new InvalidDataException("The JBIG2 page has multiple page information segments.");
            }

            page = ReadHeader(data);
            return;
        }

        if (page is not { } information)
        {
            throw new InvalidDataException("A JBIG2 page segment precedes its page information.");
        }

        ended = type == SegmentPayloads.EndOfPage;
        if (type != SegmentPayloads.EndOfStripe)
        {
            return;
        }

        stripeEnd = ReadStripeEnd(data, information, stripeEnd);
    }

    /// <summary>Reads the fixed page information payload.</summary>
    /// <param name="data">The page information segment payload.</param>
    /// <returns>The page information.</returns>
    /// <exception cref="InvalidDataException">The page information is incomplete or has invalid dimensions.</exception>
    private static PageInformation ReadHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length != PageHeaderLength)
        {
            throw new InvalidDataException("The JBIG2 page information has an invalid length.");
        }

        var width = BinaryPrimitives.ReadUInt32BigEndian(data);
        var height = BinaryPrimitives.ReadUInt32BigEndian(data[sizeof(uint)..]);
        var stripeInformation = BinaryPrimitives.ReadUInt16BigEndian(data[(FlagsOffset + 1)..]);
        var stripeHeight = (stripeInformation & Striped) == 0 ? 0 : stripeInformation & StripeHeightMask;
        if (width is 0 or > int.MaxValue || !IsValidHeight(height, stripeHeight))
        {
            throw new InvalidDataException("The JBIG2 page dimensions are invalid.");
        }

        var flags = data[FlagsOffset];
        return new(
            new((int)width, height == UnknownHeight ? 0 : (int)height),
            (flags & DefaultPixel) != 0,
            (byte)((flags >> CombinationShift) & CombinationMask),
            (flags & OverrideCombination) != 0,
            stripeHeight);
    }

    /// <summary>Checks that a height fits a signed pixel count or can be resolved from stripes.</summary>
    /// <param name="height">The encoded page height.</param>
    /// <param name="stripeHeight">The maximum stripe height, or zero when striping is disabled.</param>
    /// <returns>True when the height is valid.</returns>
    private static bool IsValidHeight(uint height, int stripeHeight) =>
        height is not 0 and <= int.MaxValue || (height == UnknownHeight && stripeHeight != 0);

    /// <summary>Reads and validates a stripe marker's zero-based last row.</summary>
    /// <param name="data">The end-of-stripe payload.</param>
    /// <param name="page">The page information.</param>
    /// <param name="previous">The previous stripe's last row, or -1.</param>
    /// <returns>The current stripe's last row.</returns>
    /// <exception cref="InvalidDataException">The stripe is out of order, beyond the page, or exceeds the allowed height.</exception>
    private static int ReadStripeEnd(ReadOnlySpan<byte> data, PageInformation page, int previous)
    {
        if (data.Length != sizeof(uint) || page.MaximumStripeHeight == 0)
        {
            throw new InvalidDataException("The JBIG2 stripe marker is invalid for its page.");
        }

        var end = BinaryPrimitives.ReadUInt32BigEndian(data);
        if (end >= int.MaxValue || end <= previous || end - previous > page.MaximumStripeHeight
            || (page.Size.Height != 0 && end >= page.Size.Height))
        {
            throw new InvalidDataException("The JBIG2 stripe end row exceeds the page or stripe bounds.");
        }

        return (int)end;
    }

    /// <summary>Uses the final stripe to determine a page height omitted by the encoder.</summary>
    /// <param name="information">The original page information.</param>
    /// <param name="stripeEnd">The last stripe's last row, or -1.</param>
    /// <param name="ended">Whether the page reached a valid end.</param>
    /// <returns>The page information with its actual height.</returns>
    /// <exception cref="InvalidDataException">The page or the last stripe is incomplete.</exception>
    private static PageInformation ResolveHeight(PageInformation information, int stripeEnd, bool ended)
    {
        if (!ended || (information.Size.Height == 0 && stripeEnd < 0))
        {
            throw new InvalidDataException("The JBIG2 page is incomplete.");
        }

        return information.Size.Height != 0 ? information : information with { Size = new(information.Size.Width, stripeEnd + 1) };
    }

    /// <summary>Decodes a page segment, retaining intermediate regions for later refinement.</summary>
    /// <param name="segment">The segment location and type.</param>
    /// <param name="sources">The streams containing the segment and its references.</param>
    /// <param name="page">The page information.</param>
    /// <param name="pixels">The caller's page buffer.</param>
    /// <param name="auxiliary">The intermediate bitmaps held for later refinement.</param>
    /// <param name="symbols">The dictionaries supplying symbols to text regions.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="NotSupportedException">The selected page uses a region or extension not supported by this decoder.</exception>
    private static void Process(
        in Jbig2Segment segment,
        Jbig2Sources sources,
        PageInformation page,
        scoped ref Jbig2PagePixels pixels,
        scoped ref AuxiliaryRegions auxiliary,
        scoped ref SymbolStorage symbols,
        CancellationToken cancellationToken)
    {
        var type = segment.Type;
        if (type is SegmentPayloads.CodedTable or SegmentPayloads.PatternDictionary)
        {
            symbols.Register(segment, globalStream: false);
            return;
        }

        if (type <= SegmentPayloads.LosslessText)
        {
            ProcessSymbols(segment, sources, page, ref pixels, ref auxiliary, ref symbols, cancellationToken);
            return;
        }

        if (type == SegmentPayloads.Extension)
        {
            ValidateExtension(sources.Page.Slice(segment.DataOffset, segment.DataLength));
            return;
        }

        ProcessBitmap(segment, sources, page, ref pixels, ref auxiliary, ref symbols, cancellationToken);
    }

    /// <summary>Routes direct and refinement segments to the appropriate packed bitmap decoder.</summary>
    /// <param name="segment">The selected page segment.</param>
    /// <param name="sources">The page and global data.</param>
    /// <param name="page">The external combination settings.</param>
    /// <param name="pixels">The page output.</param>
    /// <param name="auxiliary">Intermediate bitmaps used by refinement.</param>
    /// <param name="symbols">The page's dictionary registry.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void ProcessBitmap(
        in Jbig2Segment segment,
        Jbig2Sources sources,
        PageInformation page,
        scoped ref Jbig2PagePixels pixels,
        scoped ref AuxiliaryRegions auxiliary,
        scoped ref SymbolStorage symbols,
        CancellationToken cancellationToken)
    {
        switch (segment.Type)
        {
            case SegmentPayloads.IntermediateHalftone or SegmentPayloads.ImmediateHalftone or SegmentPayloads.LosslessHalftone:
            {
                var dictionary = symbols.GetPattern(segment, sources, cancellationToken);
                var data = sources.Page.Slice(segment.DataOffset, segment.DataLength);
                var bitmap = HalftoneRegions.Decode(data, page, dictionary, sources.Mode, cancellationToken);
                Place(bitmap, segment.Number, segment.Type == SegmentPayloads.IntermediateHalftone, ref pixels, ref auxiliary, cancellationToken);
                break;
            }

            case SegmentPayloads.IntermediateGeneric or SegmentPayloads.ImmediateGeneric or SegmentPayloads.LosslessGeneric:
            {
                ProcessGeneric(segment, sources.Page.Slice(segment.DataOffset, segment.DataLength), page, ref pixels, ref auxiliary, cancellationToken);
                break;
            }

            case SegmentPayloads.IntermediateRefinement or SegmentPayloads.ImmediateRefinement or SegmentPayloads.LosslessRefinement:
            {
                var bitmap = RefinementSegments.Decode(segment, sources.Page, page, ref pixels, ref auxiliary, cancellationToken);
                Place(bitmap, segment.Number, segment.Type == SegmentPayloads.IntermediateRefinement, ref pixels, ref auxiliary, cancellationToken);
                break;
            }

            default:
            {
                ValidateRemainingType(segment);
                break;
            }
        }
    }

    /// <summary>Decodes a generic region directly when it can replace the whole destination.</summary>
    /// <param name="segment">The segment descriptor and its framing mode.</param>
    /// <param name="data">The complete region payload.</param>
    /// <param name="page">The selected page's composition rules.</param>
    /// <param name="pixels">The native or red-green-blue-alpha page buffer.</param>
    /// <param name="auxiliary">Previously stored regions available to later refinement.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    private static void ProcessGeneric(
        in Jbig2Segment segment,
        ReadOnlySpan<byte> data,
        PageInformation page,
        scoped ref Jbig2PagePixels pixels,
        scoped ref AuxiliaryRegions auxiliary,
        CancellationToken cancellationToken)
    {
        var streaming = segment.HasStreamingLength;
        var region = GenericRegions.ReadGenericHeader(data, streaming, page);
        var intermediate = segment.Type == SegmentPayloads.IntermediateGeneric;
        if (!intermediate && pixels.TryDecodeGeneric(data, streaming, region, cancellationToken))
        {
            return;
        }

        var bitmap = GenericRegions.Decode(data, streaming, region, cancellationToken);
        Place(bitmap, segment.Number, intermediate, ref pixels, ref auxiliary, cancellationToken);
    }

    /// <summary>Registers a dictionary or decodes a text region that uses dictionaries.</summary>
    /// <param name="segment">The segment descriptor.</param>
    /// <param name="sources">The encoded page and global data.</param>
    /// <param name="page">The page's composition settings.</param>
    /// <param name="pixels">The caller's page buffer.</param>
    /// <param name="auxiliary">Intermediate regions held until refinement.</param>
    /// <param name="symbols">The page's dictionary registry and symbol rentals.</param>
    /// <param name="cancellationToken">Cancels decoding and drawing.</param>
    private static void ProcessSymbols(
        in Jbig2Segment segment,
        Jbig2Sources sources,
        PageInformation page,
        scoped ref Jbig2PagePixels pixels,
        scoped ref AuxiliaryRegions auxiliary,
        scoped ref SymbolStorage symbols,
        CancellationToken cancellationToken)
    {
        if (segment.Type == SegmentPayloads.SymbolDictionary)
        {
            symbols.Register(segment, globalStream: false);
            return;
        }

        if (segment.Type is SegmentPayloads.IntermediateText or SegmentPayloads.ImmediateText or SegmentPayloads.LosslessText)
        {
            var bitmap = TextSegments.Decode(segment, sources, page, ref symbols, cancellationToken);
            Place(bitmap, segment.Number, segment.Type == SegmentPayloads.IntermediateText, ref pixels, ref auxiliary, cancellationToken);
            return;
        }

        ValidateRemainingType(segment);
    }

    /// <summary>Places an immediate region or transfers its rental to intermediate storage.</summary>
    /// <param name="bitmap">The decoded bitmap and its rental.</param>
    /// <param name="number">The segment number.</param>
    /// <param name="intermediate">Whether to retain the bitmap for refinement.</param>
    /// <param name="pixels">The page output.</param>
    /// <param name="auxiliary">The current intermediate bitmaps.</param>
    /// <param name="cancellationToken">Cancels drawing.</param>
    private static void Place(
        in RegionBitmap bitmap,
        uint number,
        bool intermediate,
        scoped ref Jbig2PagePixels pixels,
        scoped ref AuxiliaryRegions auxiliary,
        CancellationToken cancellationToken)
    {
        if (intermediate)
        {
            auxiliary.Store(number, bitmap);
            return;
        }

        try
        {
            pixels.Draw(bitmap, cancellationToken);
        }
        finally
        {
            bitmap.Release();
        }
    }

    /// <summary>Rejects unsupported page-associated segments which might affect rendering.</summary>
    /// <param name="segment">The remaining segment.</param>
    /// <exception cref="NotSupportedException">The segment is not page metadata.</exception>
    private static void ValidateRemainingType(in Jbig2Segment segment)
    {
        if (segment.Page != 0 && segment.Type is not (SegmentPayloads.PageInformation or SegmentPayloads.EndOfStripe
            or SegmentPayloads.EndOfPage or SegmentPayloads.Profiles))
        {
            throw new NotSupportedException($"JBIG2 segment type {segment.Type} is not supported for page decoding.");
        }
    }

    /// <summary>Accepts optional extensions but does not ignore unknown required extensions.</summary>
    /// <param name="data">The extension type and payload.</param>
    /// <exception cref="InvalidDataException">The extension type is incomplete.</exception>
    /// <exception cref="NotSupportedException">The extension is required.</exception>
    private static void ValidateExtension(ReadOnlySpan<byte> data)
    {
        if (data.Length < sizeof(uint))
        {
            throw new InvalidDataException("The JBIG2 extension segment is truncated.");
        }

        if ((BinaryPrimitives.ReadUInt32BigEndian(data) & RequiredExtension) != 0)
        {
            throw new NotSupportedException("This JBIG2 extension is required to decode the page.");
        }
    }
}
