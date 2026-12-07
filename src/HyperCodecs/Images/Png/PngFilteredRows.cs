// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Produces bounded blocks of PNG filter codes and filtered RGBA8 samples.</summary>
/// <param name="pixels">The exact packed RGBA8 area of the image.</param>
/// <param name="rowBytes">The byte count of one complete row.</param>
internal ref struct PngFilteredRows(ReadOnlySpan<byte> pixels, int rowBytes) : IPngFilteredRows
{
    /// <summary>The packed samples for the complete raster.</summary>
    private readonly ReadOnlySpan<byte> _pixels = pixels;

    /// <summary>The number of samples in one row.</summary>
    private readonly int _rowBytes = rowBytes;

    /// <summary>The position of the current row in the input.</summary>
    private int _rowStart;

    /// <summary>The number of filtered samples in the current row.</summary>
    private int _offset;

    /// <summary>Gets a value indicating whether there is another block to filter.</summary>
    readonly bool IPngFilteredRows.HasMore => _rowStart < _pixels.Length;

    /// <summary>Filters the next block and prefixes a filter code at the start of each row.</summary>
    /// <param name="block">The scratch buffer with at least one pixel and room for the filter code.</param>
    /// <param name="cancellationToken">Cancels before filtering.</param>
    /// <returns>The byte count of the filtered block, including any filter code.</returns>
    int IPngFilteredRows.ReadNext(scoped Span<byte> block, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var row = _pixels.Slice(_rowStart, _rowBytes);
        var above = _rowStart == 0 ? ReadOnlySpan<byte>.Empty : _pixels.Slice(_rowStart - _rowBytes, _rowBytes);
        var prefixLength = PngWriteFilters.WriteCode(block, _offset, above.IsEmpty);
        var count = Math.Min(block.Length - 1, _rowBytes - _offset);
        var length = prefixLength + count;
        PngWriteFilters.Filter(row, above, _offset, block[prefixLength..length], ImageSize.PixelBytes, Vector128.IsHardwareAccelerated);
        _offset += count;
        if (_offset == _rowBytes)
        {
            _rowStart += _rowBytes;
            _offset = 0;
        }

        return length;
    }
}
