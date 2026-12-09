// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Borrows a BMP or DIB and writes packed top-down display rows.</summary>
[DebuggerDisplay("{Size}, {Format}")]
public readonly ref struct BmpRaster
{
    /// <summary>The bounded BMP file or standalone DIB.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The byte offset of the DIB header within the borrowed input.</summary>
    private readonly int _dibOffset;

    /// <summary>The validated row layout, palette, and pixel masks.</summary>
    private readonly BmpLayout _layout;

    /// <summary>The behaviour for an index outside the declared palette.</summary>
    private readonly BmpRasterReadMode _mode;

    /// <summary>Initializes a new instance of the <see cref="BmpRaster"/> struct.</summary>
    /// <param name="source">The unchanged bitmap bytes.</param>
    /// <param name="dibOffset">The location of the DIB header within the source.</param>
    /// <param name="layout">The validated bitmap layout.</param>
    /// <param name="mode">The rules for missing palette entries.</param>
    internal BmpRaster(ReadOnlySpan<byte> source, int dibOffset, scoped in BmpLayout layout, BmpRasterReadMode mode)
    {
        _source = source;
        _dibOffset = dibOffset;
        _layout = layout;
        _mode = mode;
        var indexed = new BmpIndexedImage(source[dibOffset..], in layout);
        var color = layout.Masks.Alpha.Maximum == 0 ? BmpRasterFormat.RedGreenBlue24 : BmpRasterFormat.BlueGreenRedAlpha32;
        Format = indexed.IsBlackAndWhite ? BmpRasterFormat.Bilevel1 : color;
    }

    /// <summary>Gets the bitmap dimensions.</summary>
    public ImageSize Size => _layout.Header.Size;

    /// <summary>Gets the packed pixel layout written by <see cref="Decode"/>.</summary>
    public BmpRasterFormat Format { get; }

    /// <summary>Gets the byte count of one packed row, without the source alignment bytes.</summary>
    /// <exception cref="InvalidDataException">The output row does not fit in a span.</exception>
    public int RowBytes => Format switch
    {
        BmpRasterFormat.Bilevel1 => Size.Width == 0 ? 0 : ImageSize.BilevelRowBytes(Size.Width),
        BmpRasterFormat.RedGreenBlue24 => GetLength((long)Size.Width * PackedRedGreenBlueSamples.PixelBytes),
        _ => GetLength((long)Size.Width * ImageSize.PixelBytes),
    };

    /// <summary>Gets the byte count of the complete packed raster.</summary>
    /// <exception cref="InvalidDataException">The output does not fit in a span.</exception>
    public int ByteCount => GetLength((long)RowBytes * Size.Height);

    /// <summary>Writes consecutive top-down rows. Non-byte-aligned channel masks are scaled to bytes with truncation.</summary>
    /// <param name="destination">Receives exactly <see cref="ByteCount"/> bytes; excess space is left unchanged.</param>
    /// <param name="cancellationToken">Cancels scanline or run-length decoding.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the raster.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the encoded bitmap.</exception>
    /// <exception cref="InvalidDataException">The raster is too large or its pixel payload is invalid.</exception>
    /// <exception cref="InvalidOperationException">No bitmap was opened.</exception>
    public void Decode(Span<byte> destination, CancellationToken cancellationToken)
    {
        var output = BmpLayout.ValidateDestination(_source, destination, ByteCount, cancellationToken);
        var dib = _source[_dibOffset..];
        if (Format == BmpRasterFormat.Bilevel1)
        {
            new BmpIndexedImage(dib, in _layout).DecodeBilevel(output, cancellationToken);
            return;
        }

        var header = _layout.Header;
        var pixels = dib.Slice(_layout.PixelOffset, _layout.PixelLength);
        Span<uint> paletteStorage = _layout.PaletteCount == 0 ? [] : stackalloc uint[BmpPalette.MaximumEntries];
        var palette = ReadPalette(dib, paletteStorage, cancellationToken);
        if (header.Compression is BmpCompression.RunLength4 or BmpCompression.RunLength8)
        {
            BmpRunLengths.Decode(pixels, output, header, palette, redGreenBlue: true, cancellationToken);
            return;
        }

        BmpRasterRows.Decode(pixels, output, in _layout, Format, RowBytes, palette, cancellationToken);
    }

    /// <summary>Checks a raster or row extent before narrowing it.</summary>
    /// <param name="length">The required number of output bytes.</param>
    /// <returns>The checked length.</returns>
    /// <exception cref="InvalidDataException">The output does not fit in a span.</exception>
    private static int GetLength(long length) => length <= int.MaxValue ? (int)length : throw new InvalidDataException("The BMP raster does not fit in a single buffer.");

    /// <summary>Reads the declared colours and optionally fills missing entries with the final colour.</summary>
    /// <param name="dib">The bounded bitmap data.</param>
    /// <param name="storage">Space for the decoded palette.</param>
    /// <param name="cancellationToken">Cancels reading the palette.</param>
    /// <returns>The colours available to the row decoder.</returns>
    private ReadOnlySpan<uint> ReadPalette(scoped ReadOnlySpan<byte> dib, Span<uint> storage, CancellationToken cancellationToken)
    {
        var declared = storage[.._layout.PaletteCount];
        BmpPalette.Read(dib[_layout.PaletteOffset..], declared, _layout.Header.PaletteStride, cancellationToken);
        if (_mode == BmpRasterReadMode.Strict || declared.IsEmpty || _layout.Header.BitsPerPixel > BmpHeader.IndexDepth)
        {
            return declared;
        }

        var expanded = storage[..(1 << _layout.Header.BitsPerPixel)];
        expanded[declared.Length..].Fill(declared[^1]);
        return expanded;
    }
}
