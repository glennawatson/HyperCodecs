// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Views the stored coefficients without taking ownership of their rented arrays.</summary>
/// <param name="single">The storage if the entire frame fits in one page.</param>
/// <param name="pages">The coefficient arrays in row order.</param>
/// <param name="layout">The geometry of the complete padded scan.</param>
internal readonly ref struct JpegProgressiveBuffer(Span<short> single, ReadOnlySpan<short[]> pages, JpegProgressiveLayout layout)
{
    /// <summary>The contiguous storage used for single-page frames.</summary>
    private readonly Span<short> _single = single;

    /// <summary>The rented arrays which back this view.</summary>
    private readonly ReadOnlySpan<short[]> _pages = pages;

    /// <summary>Gets the layout of the interleaved frame.</summary>
    internal JpegProgressiveLayout Layout { get; } = layout;

    /// <summary>Gets the writable portion of a single pooled page.</summary>
    /// <param name="page">The page index.</param>
    /// <returns>The unpadded coefficient storage.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<short> Page(int page) => _pages.IsEmpty ? _single : _pages[page].AsSpan(0, Layout.PageSamples(page));

    /// <summary>Gets all padded minimum coded units in one row.</summary>
    /// <param name="row">The interleaved minimum coded unit row index.</param>
    /// <returns>The row in minimum coded unit order.</returns>
    internal ReadOnlySpan<short> Row(int row)
    {
        if (_pages.IsEmpty)
        {
            return _single.Slice(row * Layout.RowSamples, Layout.RowSamples);
        }

        var page = Math.DivRem(row, Layout.RowsPerPage, out var within);
        return _pages[page].AsSpan(within * Layout.RowSamples, Layout.RowSamples);
    }
}
