// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Dcx;
using HyperCodecs.Images.Pcx;

namespace HyperCodecs.Images;

/// <summary>Reads and writes DCX files containing PCX pages.</summary>
public static class DcxImages
{
    /// <summary>Appends a DCX file containing the supplied PCX pages in order without re-encoding them.</summary>
    /// <param name="pages">One to 1024 complete PCX files, including their headers and any palettes. The writer checks headers but does not decode the payloads.</param>
    /// <param name="destination">The writer receiving the DCX file.</param>
    /// <param name="cancellationToken">Cancels writing. The destination may contain a partial file.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The page count or a page offset cannot fit in the DCX directory.</exception>
    /// <exception cref="InvalidDataException">A page is shorter than a PCX header and payload, or has an invalid PCX header.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Encode(ReadOnlySpan<ReadOnlyMemory<byte>> pages, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        DcxEncoder.Encode(pages, destination, cancellationToken);

    /// <summary>Counts pages from the directory without decoding PCX data.</summary>
    /// <param name="source">The complete DCX file.</param>
    /// <param name="cancellationToken">Cancels directory traversal.</param>
    /// <returns>The number of pages.</returns>
    /// <exception cref="InvalidDataException">The page directory is invalid.</exception>
    public static int GetPageCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        DcxPageTable.Read(source, cancellationToken).Length / sizeof(uint);

    /// <summary>Reads the dimensions of one page without decoding any pixels.</summary>
    /// <param name="source">The complete DCX file.</param>
    /// <param name="pageIndex">The zero-based index in the page directory.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The page dimensions in pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page index is outside the directory.</exception>
    /// <exception cref="InvalidDataException">The directory or page header is invalid.</exception>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        var range = GetPageRange(source, pageIndex, cancellationToken);
        return PcxImage.GetSize(source[range], cancellationToken);
    }

    /// <summary>Writes one page as packed, top-down RGBA8 without decoding earlier pages.</summary>
    /// <param name="source">The complete DCX file.</param>
    /// <param name="pageIndex">The zero-based index in the page directory.</param>
    /// <param name="destination">The output buffer, with at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels directory traversal or decoding.</param>
    /// <returns>The decoded page dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page index is outside the directory or the destination is too short.</exception>
    /// <exception cref="InvalidDataException">The directory or page is invalid.</exception>
    public static ImageSize Decode(ReadOnlyMemory<byte> source, int pageIndex, Span<byte> destination, CancellationToken cancellationToken)
    {
        var bytes = source.Span;
        var range = GetPageRange(bytes, pageIndex, cancellationToken);
        return PcxImage.Decode(bytes[range], destination, cancellationToken);
    }

    /// <summary>Bounds the requested page before reading any embedded PCX bytes.</summary>
    /// <param name="source">The complete DCX file.</param>
    /// <param name="pageIndex">The zero-based index in the page directory.</param>
    /// <param name="cancellationToken">Cancels directory traversal.</param>
    /// <returns>The selected PCX extent.</returns>
    private static Range GetPageRange(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        var entries = DcxPageTable.Read(source, cancellationToken);
        return DcxPageTable.GetPage(entries, source.Length, pageIndex);
    }
}
