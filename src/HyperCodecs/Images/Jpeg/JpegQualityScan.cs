// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Finds the primary discrete cosine transform table in effect at the first JPEG scan.</summary>
internal static class JpegQualityScan
{
    /// <summary>The scan payload bytes other than the two-byte component selectors (T.81 B.2.3).</summary>
    private const int ScanPrefixAndSuffix = 4;

    /// <summary>Locates the last definition of the first frame component's quantisation table before SOS.</summary>
    /// <param name="jpeg">The interchange JPEG data.</param>
    /// <param name="cancellationToken">Cancels scanning the marker segments.</param>
    /// <returns>The table entries in wire order, or an empty span when unavailable.</returns>
    internal static ReadOnlySpan<byte> ReadPrimaryTable(ReadOnlySpan<byte> jpeg, CancellationToken cancellationToken)
    {
        if (!JpegHeader.Matches(jpeg))
        {
            return [];
        }

        Span<Range> tables = stackalloc Range[JpegQuantisation.TableCount];
        tables.Clear();
        var unread = jpeg[sizeof(ushort)..];
        var primary = -1;
        var allowWide = false;
        while (!unread.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!JpegHeader.TryReadMarker(ref unread, out var marker) || JpegHeader.IsUnexpectedBeforeScan(marker) || !JpegHeader.TryReadSegment(ref unread, out var segment))
            {
                return [];
            }

            if (marker == JpegMarker.StartOfScan)
            {
                return IsScanHeader(segment) ? Select(jpeg, tables, primary, allowWide) : [];
            }

            if (!ReadHeaderMarker(marker, segment, jpeg.Length - unread.Length - segment.Length, tables, ref primary, ref allowWide))
            {
                return [];
            }
        }

        return [];
    }

    /// <summary>Checks that the scan payload contains the declared component selectors.</summary>
    /// <param name="segment">The scan header payload.</param>
    /// <returns>Whether the payload length is consistent with the declared components.</returns>
    private static bool IsScanHeader(ReadOnlySpan<byte> segment) => segment.Length > ScanPrefixAndSuffix && segment[0] != 0
        && segment.Length == ScanPrefixAndSuffix + (segment[0] * sizeof(ushort));

    /// <summary>Reads table and frame selectors while skipping other header segments by length.</summary>
    /// <param name="marker">The header marker.</param>
    /// <param name="segment">The payload after its length field.</param>
    /// <param name="offset">The position of the payload within the JPEG.</param>
    /// <param name="tables">The location of the latest definition for each table.</param>
    /// <param name="primary">The first component selector, or -1 before SOF.</param>
    /// <param name="allowWide">Whether the discrete cosine transform frame allows wide table entries.</param>
    /// <returns>Whether marker syntax needed for estimation is valid.</returns>
    private static bool ReadHeaderMarker(JpegMarker marker, ReadOnlySpan<byte> segment, int offset, Span<Range> tables, ref int primary, ref bool allowWide) =>
        marker == JpegMarker.DefineQuantisationTable
            ? RememberTables(segment, offset, tables)
            : !JpegHeader.IsFrame(marker) || (primary < 0 && JpegHeader.TryReadPrimaryTable(segment, marker, out primary, out allowWide));

    /// <summary>Records each valid table location, replacing earlier definitions of the same destination (T.81 B.2.4.1).</summary>
    /// <param name="segment">A DQT payload containing one or more tables.</param>
    /// <param name="offset">The payload's offset in the encoded JPEG.</param>
    /// <param name="tables">The location of the most recent definition for each table.</param>
    /// <returns>Whether the payload is a sequence of complete table definitions.</returns>
    private static bool RememberTables(ReadOnlySpan<byte> segment, int offset, Span<Range> tables)
    {
        if (segment.IsEmpty)
        {
            return false;
        }

        while (!segment.IsEmpty)
        {
            var length = JpegQuantisation.DefinitionBytes(segment[0], out var table);
            if (length == 0 || segment.Length <= length)
            {
                return false;
            }

            var end = offset + 1 + length;
            tables[table] = new(offset + 1, end);
            segment = segment[(length + 1)..];
            offset = end;
        }

        return true;
    }

    /// <summary>Selects the entries of the primary table when legal for the frame's sample precision.</summary>
    /// <param name="jpeg">The encoded JPEG.</param>
    /// <param name="tables">Table entry ranges within the source.</param>
    /// <param name="primary">The first component's table selector, if present.</param>
    /// <param name="allowWide">Whether sixteen-bit entries are permitted.</param>
    /// <returns>The selected entries, or an empty span.</returns>
    private static ReadOnlySpan<byte> Select(ReadOnlySpan<byte> jpeg, scoped ReadOnlySpan<Range> tables, int primary, bool allowWide)
    {
        if (primary < 0)
        {
            return [];
        }

        var entries = jpeg[tables[primary]];
        return allowWide || entries.Length == JpegDiscreteCosineTransformOrder.Coefficients ? entries : [];
    }
}
