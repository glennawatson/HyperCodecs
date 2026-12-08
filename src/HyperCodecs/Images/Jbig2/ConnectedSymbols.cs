// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Extracts exact eight-connected ink components as packed symbols.</summary>
internal static class ConnectedSymbols
{
    /// <summary>The initial capacity of the reusable glyph scratch buffer.</summary>
    private const int InitialGlyphBytes = 256;

    /// <summary>Extracts every black pixel once, in strip order, leaving the work bitmap white.</summary>
    /// <param name="bitmap">A mutable white-one copy from the first marked row onward.</param>
    /// <param name="size">The dimensions of the work bitmap.</param>
    /// <param name="firstRow">The first nonwhite row in page coordinates.</param>
    /// <param name="atlas">The collection retaining unique glyphs across pages.</param>
    /// <param name="instances">The accumulated page positions.</param>
    /// <param name="cancellationToken">Cancels the scan or component traversal.</param>
    internal static void Collect(
        scoped Span<byte> bitmap,
        ImageSize size,
        int firstRow,
        scoped ref SharedSymbolAtlas atlas,
        scoped ref DictionaryScratch<SharedSymbolInstance> instances,
        CancellationToken cancellationToken)
    {
        var page = new InkPage(bitmap, size, firstRow);
        DictionaryScratch<InkRun> runs = default;
        var glyph = new FaxPayloadStorage(InitialGlyphBytes);
        try
        {
            for (var y = firstRow; y < size.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CollectRow(page, y, ref runs, ref glyph, ref atlas, ref instances, cancellationToken);
            }
        }
        finally
        {
            glyph.Release();
            runs.Release();
        }
    }

    /// <summary>Extracts glyphs seeded by the current row, sorting only when a lower run extends past an earlier glyph.</summary>
    /// <param name="page">The mutable packed page.</param>
    /// <param name="y">The row being scanned.</param>
    /// <param name="runs">The reusable traversal queue.</param>
    /// <param name="glyph">The reusable candidate bitmap.</param>
    /// <param name="atlas">The deduplicated glyphs.</param>
    /// <param name="instances">The output glyph locations.</param>
    /// <param name="cancellationToken">Cancels extraction.</param>
    private static void CollectRow(
        scoped InkPage page,
        int y,
        scoped ref DictionaryScratch<InkRun> runs,
        ref FaxPayloadStorage glyph,
        scoped ref SharedSymbolAtlas atlas,
        scoped ref DictionaryScratch<SharedSymbolInstance> instances,
        CancellationToken cancellationToken)
    {
        var row = page.Row(y);
        var width = page.Size.Width;
        var start = instances.Count;
        var ordered = true;
        var previous = 0;
        var seed = InkRows.Find(row, 0, width, byte.MaxValue);
        while (seed < width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = InkRows.Take(row, width, seed, y, mayExtendLeft: false);
            var bounds = Flood(page, first, ref runs, cancellationToken);
            var identifier = Store(bounds, runs.Values, ref glyph, ref atlas, cancellationToken);
            instances.Add(new(bounds.Left, bounds.Top, identifier));
            ordered &= bounds.Left >= previous;
            previous = bounds.Left;
            seed = InkRows.Find(row, first.Right, width, byte.MaxValue);
        }

        if (!ordered)
        {
            instances.Written[start..].Sort(CompareByColumn);
        }
    }

    /// <summary>Orders two glyphs sharing the same top row by their trimmed column.</summary>
    /// <param name="left">The first glyph.</param>
    /// <param name="right">The second glyph.</param>
    /// <returns>Their relative order along the strip.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CompareByColumn(SharedSymbolInstance left, SharedSymbolInstance right) => left.X.CompareTo(right.X);

    /// <summary>Clears every run connected to the initial interval, including diagonal neighbours.</summary>
    /// <param name="page">The mutable packed page.</param>
    /// <param name="first">The initial run, already removed from the page.</param>
    /// <param name="runs">The reusable queue, containing the complete glyph on return.</param>
    /// <param name="cancellationToken">Cancels a long component traversal.</param>
    /// <returns>The trimmed component bounds.</returns>
    private static InkBounds Flood(scoped InkPage page, InkRun first, scoped ref DictionaryScratch<InkRun> runs, CancellationToken cancellationToken)
    {
        var bounds = new InkBounds(first.Left, first.Right, first.Y, first.Y);
        runs.Clear();
        runs.Add(first);
        for (var index = 0; index < runs.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var run = runs.Values[index];
            bounds = new(Math.Min(bounds.Left, run.Left), Math.Max(bounds.Right, run.Right), bounds.Top, Math.Max(bounds.Bottom, run.Y));
            ScanNeighbour(page, run, run.Y - 1, ref runs, cancellationToken);
            ScanNeighbour(page, run, run.Y + 1, ref runs, cancellationToken);
        }

        return bounds;
    }

    /// <summary>Adds every run touching the current run on an adjacent row.</summary>
    /// <param name="page">The mutable packed page.</param>
    /// <param name="run">The current interval.</param>
    /// <param name="y">The adjacent row.</param>
    /// <param name="runs">The queue of pending intervals.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    private static void ScanNeighbour(scoped InkPage page, InkRun run, int y, scoped ref DictionaryScratch<InkRun> runs, CancellationToken cancellationToken)
    {
        if (y < page.FirstRow || y >= page.Size.Height)
        {
            return;
        }

        var row = page.Row(y);
        var left = Math.Max(0, run.Left - 1);
        var limit = run.Right < page.Size.Width ? run.Right + 1 : page.Size.Width;
        var seed = InkRows.Find(row, left, limit, byte.MaxValue);
        while (seed < limit)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var next = InkRows.Take(row, page.Size.Width, seed, y, mayExtendLeft: seed == left && left != 0);
            runs.Add(next);
            seed = InkRows.Find(row, next.Right, limit, byte.MaxValue);
        }
    }

    /// <summary>Renders one trimmed glyph in reusable scratch before looking for an exact match.</summary>
    /// <param name="bounds">The component bounding box in page coordinates.</param>
    /// <param name="runs">The ink intervals of the component.</param>
    /// <param name="scratch">Reusable storage for the candidate bitmap.</param>
    /// <param name="atlas">The dictionary of unique bitmaps.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>The retained glyph identifier.</returns>
    private static int Store(
        InkBounds bounds,
        scoped ReadOnlySpan<InkRun> runs,
        ref FaxPayloadStorage scratch,
        scoped ref SharedSymbolAtlas atlas,
        CancellationToken cancellationToken)
    {
        var size = new ImageSize(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top + 1);
        var stride = BilevelBitmap.GetStride(size.Width);
        var pixels = scratch.GetSpan(stride * size.Height)[..(stride * size.Height)];
        pixels.Clear();
        foreach (var run in runs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels.Slice((run.Y - bounds.Top) * stride, stride);
            InkRows.Set(row, run.Left - bounds.Left, run.Right - bounds.Left);
        }

        return atlas.Intern(size, pixels, cancellationToken);
    }

    /// <summary>The occupied interval of columns and first and last occupied rows.</summary>
    /// <param name="Left">The first occupied column.</param>
    /// <param name="Right">The column after the final occupied column.</param>
    /// <param name="Top">The first occupied row.</param>
    /// <param name="Bottom">The last occupied row.</param>
    private readonly record struct InkBounds(int Left, int Right, int Top, int Bottom);

    /// <summary>The row geometry of a page as its connected components are consumed.</summary>
    /// <param name="bitmap">The mutable white-one bitmap starting at the first marked row.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="firstRow">The first row represented in the bitmap.</param>
    private readonly ref struct InkPage(Span<byte> bitmap, ImageSize size, int firstRow)
    {
        /// <summary>The mutable white-one bitmap.</summary>
        private readonly Span<byte> _bitmap = bitmap;

        /// <summary>The number of packed bytes per row.</summary>
        private readonly int _stride = BilevelBitmap.GetStride(size.Width);

        /// <summary>Gets the visible bitmap dimensions.</summary>
        internal ImageSize Size { get; } = size;

        /// <summary>Gets the first accessible scan line in page coordinates.</summary>
        internal int FirstRow { get; } = firstRow;

        /// <summary>Gets the writable bytes of one scan line.</summary>
        /// <param name="y">The row index.</param>
        /// <returns>The packed row and its padding bits.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Span<byte> Row(int y) => _bitmap.Slice((y - FirstRow) * _stride, _stride);
    }
}
