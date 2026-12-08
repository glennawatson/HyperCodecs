// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Reads the tables and scans of a non-differential JPEG discrete cosine transform frame.</summary>
/// <param name="coefficients">The padded component coefficient planes.</param>
/// <param name="components">The frame component geometry.</param>
/// <param name="componentTables">The quantisation tables latched for each component.</param>
/// <param name="layout">The interleaved minimum coded unit geometry.</param>
/// <param name="header">The coding process and original sample precision.</param>
/// <param name="recoverTruncated">Whether an incomplete Huffman frame can be reconstructed.</param>
internal readonly ref struct JpegDiscreteCosineTransformFrame(
    Span<int> coefficients,
    ReadOnlySpan<JpegComponent> components,
    Span<ushort> componentTables,
    JpegLayout layout,
    in JpegHeader header,
    bool recoverTruncated)
{
    /// <summary>The maximum number of supported components in a scan.</summary>
    private const int ComponentLimit = 4;

    /// <summary>The selector mask for the arithmetic destinations implicitly defined by SOI.</summary>
    private const int ArithmeticDestinations = (1 << JpegHuffman.TableCount) - 1;

    /// <summary>The padded coefficient planes.</summary>
    private readonly Span<int> _coefficients = coefficients;

    /// <summary>The component geometry in frame order.</summary>
    private readonly ReadOnlySpan<JpegComponent> _components = components;

    /// <summary>The quantisation tables latched for each component.</summary>
    private readonly Span<ushort> _componentTables = componentTables;

    /// <summary>The frame's original sample precision.</summary>
    private readonly int _precision = header.Precision;

    /// <summary>Whether this frame sends coefficients across progressive scans.</summary>
    private readonly bool _progressive = header.Process == JpegMarker.StartOfFrame2;

    /// <summary>Whether this sequential frame uses arithmetic entropy coding.</summary>
    private readonly bool _arithmetic = header.Process == JpegMarker.StartOfFrame9;

    /// <summary>Whether the reader can reconstruct an incomplete Huffman frame.</summary>
    private readonly bool _recoverTruncated = recoverTruncated && header.Process != JpegMarker.StartOfFrame9;

    /// <summary>The offset after the first scan's DNL marker, or zero when absent.</summary>
    private readonly int _defineNumberOfLinesMarkerEnd = header.DnlMarkerEnd;

    /// <summary>Reads the frame's coefficient scans up to the end-of-image marker.</summary>
    /// <param name="input">The frame and its container-supplied tables and scan, if any.</param>
    /// <param name="cancellationToken">Cancels table parsing and entropy decoding.</param>
    /// <returns>The number of unused bytes following the end marker.</returns>
    /// <exception cref="InvalidDataException">The end-of-image marker is missing.</exception>
    internal int Read(in JpegDiscreteCosineTransformInput input, CancellationToken cancellationToken)
    {
        Span<JpegHuffmanRange> ranges = stackalloc JpegHuffmanRange[JpegHuffman.TableCount * JpegHuffman.CodeLengths];
        Span<byte> symbols = stackalloc byte[JpegHuffman.TableCount * JpegHuffman.SymbolsPerTable];
        Span<ushort> prefixes = stackalloc ushort[JpegHuffman.TableCount * JpegHuffman.PrefixEntries];
        Span<ushort> quantisation = stackalloc ushort[JpegQuantisation.TableCount * JpegDiscreteCosineTransformOrder.Coefficients];
        Span<JpegArithmeticCondition> conditioning = stackalloc JpegArithmeticCondition[JpegArithmeticCondition.Destinations];
        conditioning.Fill(JpegArithmeticCondition.Default);
        var huffman = JpegInitialTables.Read(input.InitialTables, new(ranges, symbols, prefixes, 0), quantisation, _precision, cancellationToken);
        var scan = input.Scan;
        if (!scan.Header.IsEmpty)
        {
            ReadMarkerless(scan, huffman, quantisation, conditioning, cancellationToken);
            return 0;
        }

        var globalQuantisation = input.InitialTables.IsEmpty || input.AllowTableOverrides ? 0 : JpegQuantisation.Defined(quantisation);
        var globalHuffman = input.AllowTableOverrides ? 0 : huffman.Defined;
        return ReadMarkers(input.Source, huffman, quantisation, conditioning, globalQuantisation, globalHuffman, cancellationToken);
    }

    /// <summary>Rejects unexpected standalone markers or a repeated frame.</summary>
    /// <param name="marker">The next frame marker.</param>
    /// <param name="hasFrame">Whether the frame header has already appeared.</param>
    /// <returns>Whether the frame header has appeared through this marker.</returns>
    /// <exception cref="InvalidDataException">The marker is misplaced or begins a repeated frame.</exception>
    private static bool CheckMarker(JpegMarker marker, bool hasFrame)
    {
        if (marker is JpegMarker.StartOfImage or (>= JpegMarker.DefineRestart0 and <= JpegMarker.DefineRestart7)
            || (hasFrame && JpegHeader.IsFrame(marker)))
        {
            throw new InvalidDataException("Unexpected JPEG marker between scans.");
        }

        return hasFrame || JpegHeader.IsFrame(marker);
    }

    /// <summary>Processes image-local tables and scans until the frame's end marker.</summary>
    /// <param name="source">The encoded image including its start marker.</param>
    /// <param name="huffman">The loaded global Huffman tables and space for local definitions.</param>
    /// <param name="quantisation">The loaded global quantisation values and space for local definitions.</param>
    /// <param name="conditioning">The active arithmetic conditioning tables.</param>
    /// <param name="globalQuantisation">The quantisation slots owned by the enclosing container.</param>
    /// <param name="globalHuffman">The Huffman slots owned by the enclosing container.</param>
    /// <param name="cancellationToken">Cancels parsing and coefficient reading.</param>
    /// <returns>The number of unused bytes following the end marker.</returns>
    /// <exception cref="InvalidDataException">The end-of-image marker is missing.</exception>
    private int ReadMarkers(
        ReadOnlySpan<byte> source,
        scoped JpegHuffmanTables huffman,
        scoped Span<ushort> quantisation,
        scoped Span<JpegArithmeticCondition> conditioning,
        int globalQuantisation,
        int globalHuffman,
        CancellationToken cancellationToken)
    {
        Span<sbyte> progress = stackalloc sbyte[ComponentLimit * JpegDiscreteCosineTransformOrder.Coefficients];
        progress.Fill(-1);
        var scanHeader = new JpegDiscreteCosineTransformScanHeader(_components, progress, _componentTables);
        var restart = 0;
        var hasFrame = false;
        var sourceLength = source.Length;
        source = source[sizeof(ushort)..];
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = ReadFrameMarker(ref source);
            if (marker == JpegMarker.EndOfImage)
            {
                scanHeader.CheckCoverage();
                return source.Length;
            }

            hasFrame = CheckMarker(marker, hasFrame);
            JpegLineCount.ValidateMarker(marker, sourceLength - source.Length, _defineNumberOfLinesMarkerEnd);
            var segment = JpegHeader.ReadSegment(ref source);
            switch (marker)
            {
                case JpegMarker.DefineHuffmanTable:
                {
                    huffman = huffman.Define(segment, globalHuffman);
                    break;
                }

                case JpegMarker.StartOfScan:
                {
                    var tables = new JpegDiscreteCosineTransformScanTables(huffman, quantisation, conditioning);
                    var consumed = ReadScan(segment, source, tables, scanHeader, restart, false, cancellationToken);
                    source = source[consumed..];
                    break;
                }

                default:
                {
                    restart = ApplyTable(marker, segment, quantisation, conditioning, globalQuantisation, restart);
                    break;
                }
            }
        }

        if (!_recoverTruncated)
        {
            throw new InvalidDataException("The JPEG end-of-image marker is missing.");
        }

        scanHeader.CheckCoverage();
        return 0;
    }

    /// <summary>Reads a single sequential scan from a container with no JPEG markers or byte stuffing.</summary>
    /// <param name="scan">The container's scan header, local tables and entropy bytes.</param>
    /// <param name="huffman">The active Huffman definitions and their storage.</param>
    /// <param name="quantisation">The active quantisation tables and their storage.</param>
    /// <param name="conditioning">The unused arithmetic conditioning tables.</param>
    /// <param name="token">Cancels coefficient decoding.</param>
    /// <exception cref="InvalidDataException">The scan cannot consume all its encoded bytes.</exception>
    private void ReadMarkerless(
        scoped in JpegMarkerlessScan scan,
        scoped JpegHuffmanTables huffman,
        scoped Span<ushort> quantisation,
        scoped Span<JpegArithmeticCondition> conditioning,
        CancellationToken token)
    {
        if (!scan.Quantisation.IsEmpty)
        {
            JpegQuantisation.Define(scan.Quantisation, quantisation, _precision, 0);
        }

        if (!scan.Huffman.IsEmpty)
        {
            huffman = huffman.Define(scan.Huffman, 0);
        }

        Span<sbyte> progress = stackalloc sbyte[ComponentLimit * JpegDiscreteCosineTransformOrder.Coefficients];
        progress.Fill(-1);
        var scanHeader = new JpegDiscreteCosineTransformScanHeader(_components, progress, _componentTables);
        var tables = new JpegDiscreteCosineTransformScanTables(huffman, quantisation, conditioning);
        if (ReadScan(scan.Header, scan.Entropy, tables, scanHeader, 0, true, token) != scan.Entropy.Length)
        {
            throw new InvalidDataException("Extra data after the markerless JPEG scan.");
        }

        scanHeader.CheckCoverage();
    }

    /// <summary>Reads a frame marker, treating a lone marker prefix at physical end as a missing end marker.</summary>
    /// <param name="source">The remaining frame bytes.</param>
    /// <returns>The frame marker or an inferred EOI in recovery mode.</returns>
    /// <exception cref="InvalidDataException">A complete marker is invalid or required but missing.</exception>
    private JpegMarker ReadFrameMarker(ref ReadOnlySpan<byte> source)
    {
        if (JpegHeader.TryReadMarker(ref source, out var marker))
        {
            return marker;
        }

        return _recoverTruncated && JpegEntropyBits.IsIncompleteMarker(source)
            ? JpegMarker.EndOfImage
            : throw new InvalidDataException("Invalid JPEG marker.");
    }

    /// <summary>Applies an image-local quantisation, restart or arithmetic conditioning definition.</summary>
    /// <param name="marker">The segment's marker.</param>
    /// <param name="segment">The marker payload.</param>
    /// <param name="quantisation">The current quantisation values.</param>
    /// <param name="conditioning">The current arithmetic conditioning tables.</param>
    /// <param name="globalQuantisation">The table slots reserved by the enclosing container.</param>
    /// <param name="restart">The current restart interval.</param>
    /// <returns>The restart interval after this segment.</returns>
    private int ApplyTable(JpegMarker marker, ReadOnlySpan<byte> segment, Span<ushort> quantisation, Span<JpegArithmeticCondition> conditioning, int globalQuantisation, int restart)
    {
        switch (marker)
        {
            case JpegMarker.DefineArithmeticConditioning when _arithmetic:
            {
                JpegArithmeticCondition.Define(segment, conditioning);
                break;
            }

            case JpegMarker.DefineQuantisationTable:
            {
                JpegQuantisation.Define(segment, quantisation, _precision, globalQuantisation);
                break;
            }

            case JpegMarker.DefineRestartInterval:
            {
                return JpegHeader.ReadRestartInterval(segment);
            }

            default:
            {
                break;
            }
        }

        return restart;
    }

    /// <summary>Resolves the scan and decodes its coefficients.</summary>
    /// <param name="segment">The scan header payload.</param>
    /// <param name="source">The bytes after the scan header.</param>
    /// <param name="tables">The active entropy and quantisation tables.</param>
    /// <param name="scanHeader">The frame component and progression state.</param>
    /// <param name="restart">The restart interval in coded units.</param>
    /// <param name="unstuffed">Whether FF bytes are unescaped entropy data.</param>
    /// <param name="cancellationToken">Cancels entropy decoding.</param>
    /// <returns>The number of bytes consumed by the scan.</returns>
    private int ReadScan(
        ReadOnlySpan<byte> segment,
        ReadOnlySpan<byte> source,
        in JpegDiscreteCosineTransformScanTables tables,
        JpegDiscreteCosineTransformScanHeader scanHeader,
        int restart,
        bool unstuffed,
        CancellationToken cancellationToken)
    {
        var spectral = JpegDiscreteCosineTransformSpectral.Read(segment, _components.Length, _progressive);
        Span<JpegDiscreteCosineTransformSelector> selectors = stackalloc JpegDiscreteCosineTransformSelector[ComponentLimit];
        selectors = selectors[..segment[0]];
        var defined = _arithmetic ? ArithmeticDestinations : tables.Huffman.Defined;
        scanHeader.Resolve(segment.Slice(1, selectors.Length * JpegDiscreteCosineTransformSpectral.SelectorBytes), selectors, spectral, defined, tables.Quantisation);
        if (_arithmetic)
        {
            var arithmetic = new JpegArithmeticScan(_coefficients, _components, tables.Conditioning);
            return arithmetic.Read(source, selectors, layout.InterleavedUnits, restart, cancellationToken);
        }

        var entropy = new JpegDiscreteCosineTransformEntropy(_coefficients, _components, tables.Huffman, spectral, _progressive);
        return entropy.Read(source, selectors, layout.InterleavedUnits, restart, _recoverTruncated, unstuffed, cancellationToken);
    }
}
