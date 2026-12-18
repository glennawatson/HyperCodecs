// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Djvu;

namespace HyperCodecs.Images;

/// <summary>Reads pages from single-page and version 1 bundled DjVu documents.</summary>
public static class DjvuImages
{
    /// <summary>Counts the document's pages, excluding thumbnails and shared components.</summary>
    /// <param name="source">The full DjVu document.</param>
    /// <param name="cancellationToken">Cancels page discovery.</param>
    /// <returns>The number of embedded pages in directory order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int GetPageCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        DjvuContainer.GetPageCount(source, cancellationToken);

    /// <summary>Reads the stored dimensions without decoding the page.</summary>
    /// <param name="source">The full DjVu document.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="cancellationToken">Cancels page discovery.</param>
    /// <returns>The dimensions before orientation is applied.</returns>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, int pageIndex, CancellationToken cancellationToken)
    {
        var page = DjvuContainer.GetPage(source, pageIndex, cancellationToken);
        return DjvuLayers.ReadInformation(source[..page.End], page).Size;
    }

    /// <summary>Writes a page with full-size JPEG colour layers or a Group 4 mask as top-down RGBA8 in its stored orientation.</summary>
    /// <param name="source">The full DjVu document.</param>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="destination">The destination buffer, with at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels parsing, decompression and compositing.</param>
    /// <returns>The dimensions of the decoded page.</returns>
    /// <exception cref="NotSupportedException">The page uses an unsupported raster layer or shared components.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short for the page.</exception>
    /// <exception cref="InvalidDataException">The DjVu page or its raster data is malformed.</exception>
    public static ImageSize Decode(ReadOnlyMemory<byte> source, int pageIndex, Span<byte> destination, CancellationToken cancellationToken)
    {
        var page = DjvuContainer.GetPage(source.Span, pageIndex, cancellationToken);
        var pageSource = source[..page.End];
        var (size, layerStart) = DjvuLayers.ReadInformation(pageSource.Span, page);
        var length = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        var layers = DjvuLayers.Read(pageSource.Span, layerStart, cancellationToken);
        DjvuRaster.Decode(pageSource, destination[..length], layers, size, cancellationToken);
        return size;
    }
}
