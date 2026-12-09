// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Reads lossless JPEG marker segments and runs each entropy scan.</summary>
/// <param name="components">The frame component layouts.</param>
/// <param name="transforms">The per-component point transforms, filled by the scans.</param>
/// <param name="layout">The full frame sampling geometry.</param>
/// <param name="precision">The sample precision in bits.</param>
internal readonly ref struct JpegLosslessFrame(
    ReadOnlySpan<JpegComponent> components,
    Span<int> transforms,
    JpegLayout layout,
    int precision)
{
    /// <summary>The maximum number of frame components.</summary>
    private const int ComponentLimit = 4;

    /// <summary>The largest number of data units in an interleaved minimum coded unit.</summary>
    private const int UnitsPerMinimumCodedUnitLimit = 10;

    /// <summary>The component geometry in frame order.</summary>
    private readonly ReadOnlySpan<JpegComponent> _components = components;

    /// <summary>The point transforms recorded from each component's scan.</summary>
    private readonly Span<int> _transforms = transforms;

    /// <summary>Gets the frame component layouts.</summary>
    internal ReadOnlySpan<JpegComponent> Components => _components;

    /// <summary>Gets the point transform from each component's scan.</summary>
    internal ReadOnlySpan<int> Transforms => _transforms;

    /// <summary>Gets the complete frame sampling geometry.</summary>
    internal JpegLayout Layout => layout;

    /// <summary>Reads the image until all component scans and the end-of-image marker are present.</summary>
    /// <param name="source">The complete JPEG.</param>
    /// <param name="samples">The working sample planes.</param>
    /// <param name="defineNumberOfLinesMarkerEnd">The offset after the first scan's DNL marker, or zero when absent.</param>
    /// <param name="initialTables">The optional tables-only stream defined by the container.</param>
    /// <param name="cancellationToken">Cancels marker and entropy processing.</param>
    /// <exception cref="InvalidDataException">The end-of-image marker is missing.</exception>
    internal void Read(ReadOnlySpan<byte> source, Span<ushort> samples, int defineNumberOfLinesMarkerEnd, ReadOnlySpan<byte> initialTables, CancellationToken cancellationToken)
    {
        Span<JpegHuffmanRange> ranges = stackalloc JpegHuffmanRange[JpegHuffman.TableCount * JpegHuffman.CodeLengths];
        Span<byte> symbols = stackalloc byte[JpegHuffman.TableCount * JpegHuffman.SymbolsPerTable];
        Span<ushort> prefixes = stackalloc ushort[JpegHuffman.TableCount * JpegHuffman.PrefixEntries];
        var tables = JpegInitialTables.Read(initialTables, new(ranges, symbols, prefixes, 0), [], precision, cancellationToken);
        var globalTables = tables.Defined;
        var scanned = 0;
        var restartInterval = 0;
        var sourceLength = source.Length;
        source = source[sizeof(ushort)..];
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var marker = JpegHeader.ReadMarker(ref source);
            if (marker == JpegMarker.EndOfImage)
            {
                ValidateCoverage(scanned);
                return;
            }

            ValidateMarker(marker, scanned);
            JpegLineCount.ValidateMarker(marker, sourceLength - source.Length, defineNumberOfLinesMarkerEnd);
            var segment = JpegHeader.ReadSegment(ref source);
            switch (marker)
            {
                case JpegMarker.DefineHuffmanTable:
                {
                    tables = tables.Define(segment, globalTables);
                    break;
                }

                case JpegMarker.DefineRestartInterval:
                {
                    restartInterval = JpegHeader.ReadRestartInterval(segment);
                    break;
                }

                case JpegMarker.StartOfScan:
                {
                    var consumed = Scan(segment, source, tables, samples, restartInterval, ref scanned, cancellationToken);
                    source = source[consumed..];
                    break;
                }

                default:
                {
                    // The frame header and ancillary segments do not update the scan tables.
                    break;
                }
            }
        }

        throw new InvalidDataException("The JPEG end-of-image marker is missing.");
    }

    /// <summary>Rejects misplaced standalone markers and any additional frame.</summary>
    /// <param name="marker">The segment marker.</param>
    /// <param name="scanned">The components already decoded.</param>
    /// <exception cref="InvalidDataException">The marker is misplaced or begins a repeated frame.</exception>
    private static void ValidateMarker(JpegMarker marker, int scanned)
    {
        if (marker is JpegMarker.StartOfImage or (>= JpegMarker.DefineRestart0 and <= JpegMarker.DefineRestart7)
            || (scanned != 0 && JpegHeader.IsFrame(marker)))
        {
            throw new InvalidDataException("Unexpected JPEG marker between lossless scans.");
        }
    }

    /// <summary>Validates that the end of the frame follows all component scans.</summary>
    /// <param name="scanned">The components already decoded.</param>
    /// <exception cref="InvalidDataException">The end marker precedes one or more component scans.</exception>
    private void ValidateCoverage(int scanned)
    {
        if (scanned != (1 << _components.Length) - 1)
        {
            throw new InvalidDataException("Incomplete JPEG lossless component scans.");
        }
    }

    /// <summary>Resolves the scan selectors and decodes its entropy data.</summary>
    /// <param name="header">The scan header.</param>
    /// <param name="source">The unread bytes after the scan header.</param>
    /// <param name="tables">The currently defined average tables.</param>
    /// <param name="samples">The working sample planes.</param>
    /// <param name="restartInterval">The current restart interval.</param>
    /// <param name="scanned">The components already decoded.</param>
    /// <param name="cancellationToken">Cancels entropy processing.</param>
    /// <returns>The entropy bytes consumed before the next marker.</returns>
    private int Scan(
        ReadOnlySpan<byte> header,
        ReadOnlySpan<byte> source,
        in JpegHuffmanTables tables,
        Span<ushort> samples,
        int restartInterval,
        ref int scanned,
        CancellationToken cancellationToken)
    {
        var prediction = JpegLosslessScan.Parse(header, precision, _components.Length);
        Span<JpegLosslessSelector> selectors = stackalloc JpegLosslessSelector[ComponentLimit];
        selectors = selectors[..header[0]];
        var descriptors = header.Slice(1, selectors.Length * JpegLosslessScan.SelectorBytes);
        scanned = Resolve(descriptors, selectors, scanned, tables.Defined, prediction.PointTransform);
        var entropy = new JpegLosslessEntropy(samples, tables, prediction);
        return entropy.Read(source, _components, selectors, layout.InterleavedUnits, restartInterval, cancellationToken);
    }

    /// <summary>Checks each scan selector and associates it with its frame component.</summary>
    /// <param name="source">The component identifiers and table selectors.</param>
    /// <param name="selectors">The resolved scan components and tables.</param>
    /// <param name="scanned">The components already decoded.</param>
    /// <param name="defined">The currently defined average table identifiers.</param>
    /// <param name="transform">The common point transform for this scan.</param>
    /// <returns>The mask of components covered through this scan.</returns>
    /// <exception cref="InvalidDataException">The scan selects invalid or repeated components or too many samples per unit.</exception>
    private int Resolve(ReadOnlySpan<byte> source, Span<JpegLosslessSelector> selectors, int scanned, int defined, int transform)
    {
        var units = 0;
        foreach (ref var selector in selectors)
        {
            var component = JpegComponent.Find(_components, source[0]);
            var table = source[1] >> JpegHeader.NibbleBits;
            if ((scanned & (1 << component)) != 0 || table >= JpegHuffman.TablesPerClass || (defined & (1 << table)) == 0
                || (source[1] & JpegHeader.NibbleMask) != 0)
            {
                throw new InvalidDataException("Invalid JPEG lossless component or DC table selector.");
            }

            var sampling = _components[component].Sampling;
            units += sampling.Width * sampling.Height;
            selector = new(component, table);
            _transforms[component] = transform;
            scanned |= 1 << component;
            source = source[JpegLosslessScan.SelectorBytes..];
        }

        if (selectors.Length > 1 && units > UnitsPerMinimumCodedUnitLimit)
        {
            throw new InvalidDataException("Too many samples in an interleaved JPEG lossless unit.");
        }

        return scanned;
    }
}
