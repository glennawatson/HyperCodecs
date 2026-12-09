// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Writes palette indices directly into the correct rows of a packed canvas.</summary>
/// <typeparam name="TPixel">The packed palette entry and destination pixel type.</typeparam>
internal ref struct GifPixels<TPixel>
    where TPixel : unmanaged
{
    /// <summary>The caller-owned RGBA canvas.</summary>
    private readonly Span<TPixel> _canvas;

    /// <summary>The active packed RGBA palette.</summary>
    private readonly ReadOnlySpan<TPixel> _palette;

    /// <summary>The descriptor of the image being written.</summary>
    private readonly GifFrame _frame;

    /// <summary>The canvas stride in pixels.</summary>
    private readonly int _stride;

    /// <summary>The palette index that leaves the destination unchanged, or -1 to write every index.</summary>
    private readonly int _compositeTransparentIndex;

    /// <summary>The number of visible columns in a row that reaches the canvas.</summary>
    private readonly int _visibleWidth;

    /// <summary>The number of image rows that reach the canvas.</summary>
    private readonly int _visibleHeight;

    /// <summary>Whether to clip a final dictionary string to the declared pixel count.</summary>
    private readonly bool _clipAtImageEnd;

    /// <summary>The unused pixels of the current row.</summary>
    private Span<TPixel> _row;

    /// <summary>The index of the current row within the image.</summary>
    private int _rowIndex;

    /// <summary>The interlace pass, or the index of the non-interlaced increment.</summary>
    private int _pass;

    /// <summary>The number of rows still to be written.</summary>
    private int _rowsLeft;

    /// <summary>The unread columns beyond the visible portion of the current row.</summary>
    private int _hiddenColumnsLeft;

    /// <summary>Initializes a new instance of the <see cref="GifPixels{TPixel}"/> struct.</summary>
    /// <param name="canvas">The RGBA canvas.</param>
    /// <param name="palette">The active packed RGBA palette.</param>
    /// <param name="stride">The canvas stride in pixels.</param>
    /// <param name="frame">The image descriptor.</param>
    /// <param name="compositeTransparentIndex">The unchanged-pixel index, or -1 to write every index.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal GifPixels(Span<TPixel> canvas, ReadOnlySpan<TPixel> palette, int stride, scoped in GifFrame frame, int compositeTransparentIndex, CancellationToken cancellationToken)
        : this(canvas, palette, stride, frame, compositeTransparentIndex, GifFirstImageReadMode.Strict, cancellationToken)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="GifPixels{TPixel}"/> struct.</summary>
    /// <param name="canvas">The packed canvas.</param>
    /// <param name="palette">The active palette in the canvas layout.</param>
    /// <param name="stride">The canvas stride in pixels.</param>
    /// <param name="frame">The declared image rectangle and its row order.</param>
    /// <param name="compositeTransparentIndex">The unchanged-pixel index, or -1 to write every index.</param>
    /// <param name="mode">The image import rules.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal GifPixels(
        Span<TPixel> canvas,
        ReadOnlySpan<TPixel> palette,
        int stride,
        scoped in GifFrame frame,
        int compositeTransparentIndex,
        GifFirstImageReadMode mode,
        CancellationToken cancellationToken)
    {
        _canvas = canvas;
        _palette = palette;
        _frame = frame;
        _stride = stride;
        _compositeTransparentIndex = compositeTransparentIndex;
        _clipAtImageEnd = mode == GifFirstImageReadMode.PdfCompatible;
        var visible = _clipAtImageEnd ? frame.ClipToScreen(new(stride, canvas.Length / stride)) : frame;
        _visibleWidth = visible.Width;
        _visibleHeight = visible.Height;
        _pass = frame.IsInterlaced ? 0 : FirstRows.Length;
        _rowsLeft = frame.Width == 0 ? 0 : frame.Height;
        CancellationToken = cancellationToken;
        if (_rowsLeft != 0)
        {
            SelectRow();
        }
    }

    /// <summary>Gets the token that cancels decoding.</summary>
    internal readonly CancellationToken CancellationToken { get; }

    /// <summary>Gets a value indicating whether exactly the expected number of pixels have been written.</summary>
    internal readonly bool IsComplete => _rowsLeft == 0;

    /// <summary>Gets the offsets of the first rows of the interlaced passes.</summary>
    private static ReadOnlySpan<byte> FirstRows => [0, 0x04, 0x02, 1];

    /// <summary>Gets the interlaced row increments followed by the non-interlaced increment.</summary>
    private static ReadOnlySpan<byte> RowSteps => [0x08, 0x08, 0x04, 0x02, 1];

    /// <summary>Writes a palette entry inside the current row.</summary>
    /// <param name="index">The colour index.</param>
    /// <exception cref="InvalidDataException">The index is outside the palette or the image has no pixels remaining.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Write(int index)
    {
        if ((uint)index >= (uint)_palette.Length)
        {
            throw new InvalidDataException("GIF image data exceeds the palette or image bounds.");
        }

        if (_row.IsEmpty)
        {
            DiscardColumn();
            return;
        }

        if (index != _compositeTransparentIndex)
        {
            _row[0] = _palette[index];
        }

        _row = _row[1..];
        if (_row.IsEmpty && _hiddenColumnsLeft == 0)
        {
            AdvanceRow();
        }
    }

    /// <summary>Writes a dictionary string from last stored symbol to first.</summary>
    /// <param name="reversed">The dictionary string in reverse order.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void WriteReversed(scoped ReadOnlySpan<byte> reversed)
    {
        if (reversed.Length > _row.Length)
        {
            WriteAcrossRows(reversed);
            return;
        }

        // A dictionary string contains only indices from previously decoded literals.
        var target = _row[..reversed.Length];
        for (var pixelIndex = 0; pixelIndex < target.Length; pixelIndex++)
        {
            var index = reversed[^(pixelIndex + 1)];
            if (index != _compositeTransparentIndex)
            {
                target[pixelIndex] = _palette[index];
            }
        }

        _row = _row[target.Length..];
        if (_row.IsEmpty && _hiddenColumnsLeft == 0)
        {
            AdvanceRow();
        }
    }

    /// <summary>Fills any remaining visible pixels with the first palette entry.</summary>
    internal void FillMissingIndices()
    {
        while (!IsComplete)
        {
            _row.Fill(_palette[0]);
            _row = [];
            AdvanceRow();
        }
    }

    /// <summary>Writes a string that crosses a row boundary and skips clipped columns in groups.</summary>
    /// <param name="reversed">The unread string in reverse order.</param>
    private void WriteAcrossRows(scoped ReadOnlySpan<byte> reversed)
    {
        while (!reversed.IsEmpty)
        {
            if (_clipAtImageEnd && IsComplete)
            {
                return;
            }

            if (_row.IsEmpty && _hiddenColumnsLeft != 0)
            {
                var skipped = Math.Min(_hiddenColumnsLeft, reversed.Length);
                _hiddenColumnsLeft -= skipped;
                reversed = reversed[..^skipped];
                if (_hiddenColumnsLeft == 0)
                {
                    AdvanceRow();
                }
            }
            else
            {
                Write(reversed[^1]);
                reversed = reversed[..^1];
            }
        }
    }

    /// <summary>Consumes a pixel outside the screen without writing to the canvas.</summary>
    /// <exception cref="InvalidDataException">The encoded image has too many pixels.</exception>
    private void DiscardColumn()
    {
        if (_hiddenColumnsLeft == 0)
        {
            throw new InvalidDataException("GIF image data exceeds the declared image bounds.");
        }

        _hiddenColumnsLeft--;
        if (_hiddenColumnsLeft == 0)
        {
            AdvanceRow();
        }
    }

    /// <summary>Moves to the next row in storage order.</summary>
    private void AdvanceRow()
    {
        CancellationToken.ThrowIfCancellationRequested();
        _rowsLeft--;
        if (_rowsLeft == 0)
        {
            return;
        }

        _rowIndex += RowSteps[_pass];
        while (_rowIndex >= _frame.Height)
        {
            _pass++;
            _rowIndex = FirstRows[_pass];
        }

        SelectRow();
    }

    /// <summary>Sets the visible canvas slice and the count of clipped columns for the current row.</summary>
    private void SelectRow()
    {
        _row = _rowIndex < _visibleHeight && _visibleWidth != 0
            ? _canvas.Slice(((_frame.Top + _rowIndex) * _stride) + _frame.Left, _visibleWidth)
            : [];
        _hiddenColumnsLeft = _frame.Width - _row.Length;
    }
}
