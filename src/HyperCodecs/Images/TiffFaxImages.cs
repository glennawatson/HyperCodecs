// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.TiffFax;

namespace HyperCodecs.Images;

/// <summary>Reads and writes the black-and-white TIFF-FX profiles S and F defined in RFC 3949.</summary>
public static class TiffFaxImages
{
    /// <summary>Validates the page directories and counts the pages in the main chain.</summary>
    /// <param name="source">The classic TIFF-FX file.</param>
    /// <param name="cancellationToken">Cancels directory validation.</param>
    /// <returns>The number of page directories.</returns>
    /// <exception cref="InvalidDataException">A directory or its fax fields are invalid.</exception>
    /// <exception cref="NotSupportedException">A page declares a profile other than S or F.</exception>
    public static int GetPageCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var pages = new TiffFaxPages(source);
        var count = 0;
        while (pages.MoveNext(cancellationToken))
        {
            _ = TiffFaxPage.Validate(pages.Current, pages.GlobalParameters, cancellationToken);
            count++;
        }

        return count;
    }

    /// <summary>Reads the stored dimensions of a fax page without decoding its pixels.</summary>
    /// <param name="source">The classic TIFF-FX file.</param>
    /// <param name="pageIndex">The zero-based index in the main page chain.</param>
    /// <param name="cancellationToken">Cancels directory validation.</param>
    /// <returns>The page dimensions in stored row and column order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page index is outside the main page chain.</exception>
    /// <exception cref="InvalidDataException">The selected page or its fax fields are invalid.</exception>
    /// <exception cref="NotSupportedException">The page declares a profile other than S or F.</exception>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        cancellationToken.ThrowIfCancellationRequested();
        var pages = new TiffFaxPages(source);
        var count = 0;
        while (count <= pageIndex && pages.MoveNext(cancellationToken))
        {
            count++;
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, count);
        return TiffFaxPage.Validate(pages.Current, pages.GlobalParameters, cancellationToken);
    }

    /// <summary>Validates and decodes a fax page as opaque RGBA8, in stored row and column order.</summary>
    /// <param name="source">The classic TIFF-FX file.</param>
    /// <param name="pageIndex">The zero-based index in the main page chain.</param>
    /// <param name="destination">At least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels validation and decoding.</param>
    /// <returns>The page dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page index is outside the main page chain or the destination is too short.</exception>
    /// <exception cref="InvalidDataException">The page metadata or compressed data are invalid.</exception>
    /// <exception cref="NotSupportedException">The page declares a profile other than S or F.</exception>
    public static ImageSize Decode(ReadOnlyMemory<byte> source, int pageIndex, Span<byte> destination, CancellationToken cancellationToken)
    {
        _ = GetSize(source.Span, pageIndex, cancellationToken);
        return TiffImages.Decode(source, pageIndex, destination, cancellationToken);
    }

    /// <summary>Appends one classic little-endian TIFF-FX document with one compressed strip per page.</summary>
    /// <param name="pages">The pages in document order, each with exactly one packed bilevel bitmap.</param>
    /// <param name="profile">The TIFF-FX profile used for every page.</param>
    /// <param name="destination">The writer to receive the document.</param>
    /// <param name="cancellationToken">Cancels encoding; the writer may contain an incomplete document.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The profile, page count, dimensions, resolution, or packed bitmap length is invalid.</exception>
    /// <exception cref="InvalidOperationException">The encoded document exceeds classic TIFF's 32-bit offset range.</exception>
    public static void Encode(ReadOnlySpan<TiffFaxPageSource> pages, TiffFaxProfile profile, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        TiffFaxEncoder.Encode(pages, profile, destination, cancellationToken);
    }
}
