// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Bmp;

/// <summary>Borrows a BMP or DIB and decodes its original packed palette indices.</summary>
[DebuggerDisplay("{Size}, {BitDepth} bits per index, {PaletteCount} colours")]
public readonly ref struct BmpIndexedImage
{
    /// <summary>The validated DIB bytes.</summary>
    private readonly ReadOnlySpan<byte> _dib;

    /// <summary>The validated palette and row layout.</summary>
    private readonly BmpLayout _layout;

    /// <summary>Initializes a new instance of the <see cref="BmpIndexedImage"/> struct.</summary>
    /// <param name="dib">The unchanged DIB bytes.</param>
    /// <param name="layout">The validated indexed bitmap layout.</param>
    internal BmpIndexedImage(ReadOnlySpan<byte> dib, scoped in BmpLayout layout)
    {
        _dib = dib;
        _layout = layout;
    }

    /// <summary>Gets the image dimensions.</summary>
    public ImageSize Size => _layout.Header.Size;

    /// <summary>Gets the number of bits per palette index.</summary>
    public int BitDepth => _layout.Header.BitsPerPixel;

    /// <summary>Gets the number of entries in the opaque palette.</summary>
    public int PaletteCount => _layout.PaletteCount;

    /// <summary>Gets the byte count of one packed output row, excluding the original BMP alignment bytes.</summary>
    public int RowBytes => (int)((((long)Size.Width * BitDepth) + BmpHeader.IndexDepth - 1) / BmpHeader.IndexDepth);

    /// <summary>Gets the byte count of the complete packed raster.</summary>
    /// <exception cref="InvalidDataException">The raster does not fit in one span.</exception>
    public int ByteCount => RowBytes <= int.MaxValue / Size.Height
        ? RowBytes * Size.Height
        : throw new InvalidDataException("The packed BMP raster does not fit in a single buffer.");

    /// <summary>Gets whether a one-bit image has one black and one white palette entry.</summary>
    public bool IsBlackAndWhite => TryGetBilevelPolarity(out _);

    /// <summary>Copies the palette as consecutive RGB8 triplets in index order.</summary>
    /// <param name="destination">Receives three bytes per entry. Any excess bytes remain unchanged.</param>
    /// <param name="cancellationToken">Cancels palette conversion.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the palette.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the source.</exception>
    public void CopyPaletteRedGreenBlue(Span<byte> destination, CancellationToken cancellationToken)
    {
        const int RedGreenBlueBytes = 3;
        var target = BmpLayout.ValidateDestination(_dib, destination, PaletteCount * RedGreenBlueBytes, cancellationToken);
        var stride = _layout.Header.PaletteStride;
        var palette = _dib[_layout.PaletteOffset..];
        for (var index = 0; index < PaletteCount; index++)
        {
            var redGreenBlue = target.Slice(index * RedGreenBlueBytes, RedGreenBlueBytes);
            var blueGreenRed = palette[(index * stride)..];
            redGreenBlue[0] = blueGreenRed[BmpPalette.RedByte];
            redGreenBlue[1] = blueGreenRed[1];
            redGreenBlue[BmpPalette.RedByte] = blueGreenRed[0];
        }
    }

    /// <summary>Decodes top-down indices at the original bit depth, most significant samples first with zero row-end padding bits.</summary>
    /// <param name="destination">Receives exactly <see cref="ByteCount"/> bytes. Any excess bytes remain unchanged.</param>
    /// <param name="cancellationToken">Cancels row or run decoding.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the raster.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the source.</exception>
    /// <exception cref="InvalidDataException">The pixel data is invalid or the packed raster is too large.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Decode(Span<byte> destination, CancellationToken cancellationToken) => Decode(destination, false, cancellationToken);

    /// <summary>Decodes a black-and-white bitmap to top-down packed rows where one means white.</summary>
    /// <param name="destination">Receives exactly <see cref="ByteCount"/> bytes. Any excess bytes remain unchanged.</param>
    /// <param name="cancellationToken">Cancels row decoding.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot hold the raster.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the source.</exception>
    /// <exception cref="NotSupportedException">The bitmap is not one bit with a black-and-white palette.</exception>
    public void DecodeBilevel(Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetBilevelPolarity(out var invert))
        {
            throw new NotSupportedException("Bilevel BMP output requires one black and one white entry in a one-bit bitmap.");
        }

        Decode(destination, invert, cancellationToken);
    }

    /// <summary>Routes packed output to the raw row or run-length decoder.</summary>
    /// <param name="destination">Receives the packed index rows.</param>
    /// <param name="invert">Whether to reverse black and white indices.</param>
    /// <param name="cancellationToken">Cancels row decoding.</param>
    private void Decode(Span<byte> destination, bool invert, CancellationToken cancellationToken)
    {
        var target = BmpLayout.ValidateDestination(_dib, destination, ByteCount, cancellationToken);
        var pixels = _dib.Slice(_layout.PixelOffset, _layout.PixelLength);
        if (_layout.Header.Compression == BmpCompression.RedGreenBlue)
        {
            BmpPackedRows.Decode(pixels, target, in _layout, RowBytes, invert, cancellationToken);
        }
        else
        {
            BmpPackedRunLengths.Decode(pixels, target, in _layout, RowBytes, cancellationToken);
        }
    }

    /// <summary>Determines whether the first entry denotes white in a black-and-white palette.</summary>
    /// <param name="invert">Receives whether index zero means white.</param>
    /// <returns>Whether the bitmap is black and white.</returns>
    private bool TryGetBilevelPolarity(out bool invert)
    {
        const int TwoEntries = 2;
        const uint Black = 0xFF000000;
        invert = false;
        if (BitDepth != BmpHeader.MonochromeDepth || PaletteCount != TwoEntries)
        {
            return false;
        }

        var palette = _dib[_layout.PaletteOffset..];
        var first = BmpPalette.ReadBlueGreenRed(palette);
        var second = BmpPalette.ReadBlueGreenRed(palette[_layout.Header.PaletteStride..]);
        invert = first == uint.MaxValue && second == Black;
        return invert || (first == Black && second == uint.MaxValue);
    }
}
