// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Borrows a TIFF page and decodes it to a packed format suited to its colour model.</summary>
[DebuggerDisplay("{Size}, {Format}")]
public readonly ref struct TiffRaster
{
    /// <summary>The unchanged encoded TIFF.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The owner when the source span borrows memory from a manager.</summary>
    private readonly MemoryManager<byte>? _sourceOwner;

    /// <summary>The sample layout and checked segment table views.</summary>
    private readonly TiffPageLayout _layout;

    /// <summary>The output layout and precision rule.</summary>
    private readonly TiffRasterOutput _output;

    /// <summary>Initializes a new instance of the <see cref="TiffRaster"/> struct.</summary>
    /// <param name="source">The encoded TIFF.</param>
    /// <param name="sourceOwner">The optional owner of those bytes.</param>
    /// <param name="layout">The selected page's layout.</param>
    /// <param name="output">The corresponding packed output layout and conversion.</param>
    internal TiffRaster(ReadOnlySpan<byte> source, MemoryManager<byte>? sourceOwner, TiffPageLayout layout, TiffRasterOutput output)
    {
        _source = source;
        _sourceOwner = sourceOwner;
        _layout = layout;
        _output = output;
    }

    /// <summary>Gets the page dimensions in stored row and column order.</summary>
    public ImageSize Size => _layout.Geometry.Size;

    /// <summary>Gets the packed layout written by <see cref="Decode"/>.</summary>
    public TiffRasterFormat Format => _output.Format;

    /// <summary>Gets the number of bytes in one packed row.</summary>
    /// <exception cref="InvalidDataException">The row cannot fit in a span.</exception>
    public int RowBytes
    {
        get
        {
            var width = Size.Width;
            if (width == 0)
            {
                return 0;
            }

            return Format == TiffRasterFormat.Bilevel1 ? ImageSize.BilevelRowBytes(width) : GetBytes(width, TiffNativeRows.BytesPerPixel(Format));
        }
    }

    /// <summary>Gets the number of bytes required to store the entire packed page.</summary>
    /// <exception cref="InvalidDataException">The page cannot fit in a span.</exception>
    public int ByteCount => GetBytes(RowBytes, Size.Height);

    /// <summary>Decodes the page in stored row order without writing past <see cref="ByteCount"/>.</summary>
    /// <param name="destination">The caller's packed buffer.</param>
    /// <param name="cancellationToken">Cancels segment decoding or row conversion.</param>
    /// <exception cref="InvalidOperationException">No page was opened.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the encoded TIFF.</exception>
    /// <exception cref="InvalidDataException">The page is damaged or does not fit in a single output span.</exception>
    public void Decode(Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_source.IsEmpty)
        {
            throw new InvalidOperationException("No TIFF page was opened.");
        }

        var length = ByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        var output = destination[..length];
        if (_source.Overlaps(output))
        {
            throw new ArgumentException("The destination overlaps the encoded TIFF.", nameof(destination));
        }

        if (Format == TiffRasterFormat.Bilevel1)
        {
            TiffBilevelPage.Decode(_source, in _layout, output, cancellationToken);
        }
        else
        {
            TiffPagePixels.DecodeSamples(_source, _layout, output, _output, cancellationToken);
        }

        GC.KeepAlive(_sourceOwner);
    }

    /// <summary>Checks the packed byte count before narrowing to a span length.</summary>
    /// <param name="count">The number of rows or pixels.</param>
    /// <param name="stride">The byte stride of a row or pixel.</param>
    /// <returns>The requested byte count.</returns>
    /// <exception cref="InvalidDataException">The packed data does not fit in a single span.</exception>
    private static int GetBytes(int count, int stride)
    {
        var length = (long)count * stride;
        return length <= int.MaxValue ? (int)length : throw new InvalidDataException("The packed TIFF data does not fit in one buffer.");
    }
}
