// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Serializes a PNG scan order (§8.1) and filters each pass independently (§9.2).</summary>
internal ref struct PngPassRows : IPngFilteredRows
{
    /// <summary>The source raster, including any padding between scanlines.</summary>
    private readonly ReadOnlySpan<byte> _pixels;

    /// <summary>The source layout and output colour type.</summary>
    private readonly PngRaster _raster;

    /// <summary>The scan order for the image.</summary>
    private readonly ReadOnlySpan<PngPass> _passes;

    /// <summary>The number of source bytes before row padding.</summary>
    private readonly int _sourceRowBytes;

    /// <summary>The number of bytes per encoded pixel.</summary>
    private readonly int _pixelBytes;

    /// <summary>Pixels per packed byte, or one for byte-aligned pixel formats.</summary>
    private readonly int _pixelsPerGroup;

    /// <summary>Whether contiguous rows also need conversion before filtering.</summary>
    private readonly bool _convert;

    /// <summary>Scratch for gathering a block from the current sparse row.</summary>
    private Span<byte> _current;

    /// <summary>Scratch for gathering a block from the preceding sparse row of the same pass.</summary>
    private Span<byte> _previous;

    /// <summary>The index of the current pass.</summary>
    private int _passIndex;

    /// <summary>The geometry of the current nonempty pass.</summary>
    private PngPass _pass;

    /// <summary>The byte count of a packed scanline in the current pass.</summary>
    private int _passRowBytes;

    /// <summary>The number of real pixels in the current pass, excluding padding bits.</summary>
    private int _passWidth;

    /// <summary>The original row coordinate of the next scanline.</summary>
    private int _y;

    /// <summary>The byte offset in the current reduced scanline.</summary>
    private int _offset;

    /// <summary>Initializes a new instance of the <see cref="PngPassRows"/> struct at the first pass.</summary>
    /// <param name="pixels">The source samples ordered from top to bottom.</param>
    /// <param name="raster">The validated source and encoded layouts.</param>
    /// <param name="current">The scratch for the current block, including an extra left pixel.</param>
    /// <param name="previous">The scratch for the same region of the previous pass row.</param>
    internal PngPassRows(ReadOnlySpan<byte> pixels, scoped in PngRaster raster, Span<byte> current, Span<byte> previous)
    {
        _pixels = pixels;
        _raster = raster;
        _passes = PngPass.ForImage(raster.Header.Interlaced);
        _current = current;
        _previous = previous;
        _sourceRowBytes = raster.SourceRowBytes;
        _pixelBytes = raster.Header.FilterStride;
        _pixelsPerGroup = Math.Max(1, PngHeader.ByteBits / raster.Header.Depth);
        _convert = raster.RequiresConversion;
        _pass = _passes[0];
        _passWidth = _pass.Width(raster.Header.Size.Width);
        _passRowBytes = (int)raster.Header.RowBytes(_passWidth);
    }

    /// <inheritdoc/>
    readonly bool IPngFilteredRows.HasMore => _passIndex < _passes.Length;

    /// <inheritdoc/>
    int IPngFilteredRows.ReadNext(scoped Span<byte> block, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var firstRow = _y == _pass.Y;
        var prefix = PngWriteFilters.WriteCode(block, _offset, firstRow);
        var count = Math.Min(block.Length - 1, _passRowBytes - _offset);
        var length = prefix + count;
        var row = _pixels.Slice(_y * _raster.Stride, _sourceRowBytes);
        var above = firstRow ? ReadOnlySpan<byte>.Empty : _pixels.Slice((_y - _pass.StepY) * _raster.Stride, _sourceRowBytes);
        Filter(row, above, block[prefix..length]);
        Advance(count);
        return length;
    }

    /// <summary>Filters a pass block, gathering sparse pixels and their left neighbours when needed.</summary>
    /// <param name="row">The full raster row containing the samples.</param>
    /// <param name="above">The previous raster row in this pass, or empty.</param>
    /// <param name="target">The filtered bytes to write.</param>
    private void Filter(ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, scoped Span<byte> target)
    {
        var offset = _offset;
        if (_pass.StepX != 1 || _convert)
        {
            // Sub and Paeth use the previous filter unit: one pixel, or one packed byte.
            offset = Math.Min(_offset, _pixelBytes);
            var startPixel = ((_offset - offset) / _pixelBytes) * _pixelsPerGroup;
            var length = target.Length + offset;
            var wholeRow = target.Length == _passRowBytes;
            CopySamples(row, _current[..length], startPixel);
            row = _current[..length];
            if (!above.IsEmpty)
            {
                if (!wholeRow)
                {
                    CopySamples(above, _previous[..length], startPixel);
                }

                above = _previous[..length];
            }

            // A pass that fits in one block can reuse the gathered row for the next Paeth prediction.
            if (wholeRow)
            {
                var previous = _previous;
                _previous = _current;
                _current = previous;
            }
        }

        PngWriteFilters.Filter(row, above, offset, target, _pixelBytes, Vector128.IsHardwareAccelerated);
    }

    /// <summary>Gathers or converts one block to the scanline layout defined by PNG (§7.2).</summary>
    /// <param name="row">The complete input row.</param>
    /// <param name="target">The filter block and any left neighbour.</param>
    /// <param name="startPixel">The first pixel within the reduced row.</param>
    private readonly void CopySamples(ReadOnlySpan<byte> row, Span<byte> target, int startPixel)
    {
        var source = row[((_pass.X + (startPixel * _pass.StepX)) * _raster.SourcePixelBytes)..];
        var depth = _raster.Header.Depth;
        if (depth < PngHeader.ByteBits)
        {
            var count = Math.Min(_passWidth - startPixel, target.Length * _pixelsPerGroup);
            PngPackedSamples.Copy(source, target, _pass.StepX, count, depth);
        }
        else if (depth == PngHeader.WideDepth)
        {
            PngPassPixels.CopyWords(source, target, _pass.StepX, _pixelBytes);
        }
        else
        {
            PngPassPixels.Copy(source, target, _pass.StepX, _raster.Layout, _pixelBytes);
        }
    }

    /// <summary>Moves to the next block, row, or nonempty pass.</summary>
    /// <param name="count">The number of pixel bytes just filtered.</param>
    private void Advance(int count)
    {
        _offset += count;
        if (_offset != _passRowBytes)
        {
            return;
        }

        _offset = 0;
        if (_raster.Header.Size.Height - _y <= _pass.StepY)
        {
            AdvancePass();
            return;
        }

        _y += _pass.StepY;
    }

    /// <summary>Skips empty passes without emitting filter codes.</summary>
    private void AdvancePass()
    {
        var size = _raster.Header.Size;
        _passIndex++;
        for (; _passIndex < _passes.Length; _passIndex++)
        {
            var pass = _passes[_passIndex];
            var width = pass.Width(size.Width);
            if (width == 0 || pass.Y >= size.Height)
            {
                continue;
            }

            _pass = pass;
            _passWidth = width;
            _passRowBytes = (int)_raster.Header.RowBytes(width);
            _y = pass.Y;
            return;
        }
    }
}
