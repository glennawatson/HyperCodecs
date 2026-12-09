// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Borrows the first image of a GIF for import without playing later frames.</summary>
[DebuggerDisplay("{Size}, opaque: {IsOpaque}")]
public readonly ref struct GifFirstImage
{
    /// <summary>The encoded GIF, kept to reject destinations that alias it.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The first image rectangle and transparency control.</summary>
    private readonly GifFrame _frame;

    /// <summary>The portion of the frame that lies within the logical screen.</summary>
    private readonly GifFrame _visible;

    /// <summary>The selected import rules for this first image.</summary>
    private readonly GifFirstImageReadMode _mode;

    /// <summary>The image data and its local palette, if present.</summary>
    private readonly GifImageData _data;

    /// <summary>The active palette in RGB byte order, which can be empty.</summary>
    private readonly ReadOnlySpan<byte> _table;

    /// <summary>Initializes a new instance of the <see cref="GifFirstImage"/> struct.</summary>
    /// <param name="source">The unchanged encoded GIF.</param>
    /// <param name="screen">The logical screen dimensions and global palette.</param>
    /// <param name="frame">The first image descriptor and graphic control data.</param>
    /// <param name="data">The first image's active palette framing and LZW cursor.</param>
    /// <param name="mode">The image import rules.</param>
    /// <exception cref="InvalidDataException">The PDF import has no colour table.</exception>
    internal GifFirstImage(ReadOnlySpan<byte> source, GifScreen screen, scoped in GifFrame frame, GifImageData data, GifFirstImageReadMode mode)
    {
        _source = source;
        _frame = frame;
        _visible = mode == GifFirstImageReadMode.Strict ? frame : frame.ClipToScreen(screen.Size);
        _data = data;
        _mode = mode;
        _table = data.GetTable(screen.GlobalPalette);
        if (mode == GifFirstImageReadMode.PdfCompatible && _table.IsEmpty)
        {
            throw new InvalidDataException("The imported GIF image has no colour table.");
        }

        Size = screen.Size;
    }

    /// <summary>Gets the dimensions of the first image's logical screen.</summary>
    public ImageSize Size { get; }

    /// <summary>Gets whether the image covers the screen and declares no transparent index.</summary>
    public bool IsOpaque => !_source.IsEmpty && _frame.Covers(Size) && _frame.Control.TransparentIndex < 0;

    /// <summary>Gets the buffer length for packed RGB24 output, when <see cref="IsOpaque"/> is true.</summary>
    public int RedGreenBlue24ByteCount => Size.Width * Size.Height * GifColours.EntryBytes;

    /// <summary>Decodes the first image into straight-alpha BGRA8, with transparent pixels outside its rectangle.</summary>
    /// <param name="destination">A packed buffer of at least <see cref="ImageSize.RedGreenBlueAlphaByteCount"/> bytes for <see cref="Size"/>.</param>
    /// <param name="cancellationToken">Cancels decoding of the first image.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the encoded GIF.</exception>
    /// <exception cref="InvalidOperationException">No GIF was opened.</exception>
    /// <exception cref="InvalidDataException">The first image's compressed data is invalid or incomplete.</exception>
    public void DecodeBlueGreenRedAlpha32(Span<byte> destination, CancellationToken cancellationToken)
    {
        var output = MemoryMarshal.Cast<byte, uint>(ValidateDestination(destination, ImageSize.PixelBytes, cancellationToken));
        if (!_frame.Covers(Size))
        {
            ClearOutsideImage(output, cancellationToken);
        }

        Span<uint> colours = stackalloc uint[GifColours.MaximumColours];
        var palette = GifColours.ReadBlueGreenRedAlpha(_table, colours, _frame.Control.TransparentIndex, _data.MinimumWidth, _mode == GifFirstImageReadMode.PdfCompatible);
        DecodePixels(output, palette, cancellationToken);
    }

    /// <summary>Decodes an opaque first image directly to packed RGB24.</summary>
    /// <param name="destination">A packed buffer of at least <see cref="RedGreenBlue24ByteCount"/> bytes.</param>
    /// <param name="cancellationToken">Cancels decoding of the first image.</param>
    /// <exception cref="NotSupportedException">The image declares transparency or does not cover the logical screen.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the encoded GIF.</exception>
    /// <exception cref="InvalidOperationException">No GIF was opened.</exception>
    /// <exception cref="InvalidDataException">The first image's compressed data is invalid or incomplete.</exception>
    public void DecodeRedGreenBlue24(Span<byte> destination, CancellationToken cancellationToken)
    {
        var output = MemoryMarshal.Cast<byte, GifRedGreenBlue24>(ValidateDestination(destination, GifColours.EntryBytes, cancellationToken));
        if (!IsOpaque)
        {
            throw new NotSupportedException("RGB24 requires an opaque GIF image covering its logical screen.");
        }

        if (!_table.IsEmpty)
        {
            DecodeTableRedGreenBlue(output, cancellationToken);
            return;
        }

        DecodeDefaultRedGreenBlue(output, cancellationToken);
    }

    /// <summary>Checks caller storage without writing to it.</summary>
    /// <param name="destination">The caller's packed pixel buffer.</param>
    /// <param name="bytesPerPixel">The size of one output pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The used prefix of the destination.</returns>
    /// <exception cref="InvalidOperationException">No GIF was opened.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the encoded GIF.</exception>
    private Span<byte> ValidateDestination(Span<byte> destination, int bytesPerPixel, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_source.IsEmpty)
        {
            throw new InvalidOperationException("No GIF was opened.");
        }

        var length = Size.Width * Size.Height * bytesPerPixel;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        destination = destination[..length];
        if (_source.Overlaps(destination))
        {
            throw new ArgumentException("The GIF source and output must not overlap.", nameof(destination));
        }

        return destination;
    }

    /// <summary>Clears only the pixels the decoder will not overwrite.</summary>
    /// <param name="output">The complete logical screen.</param>
    /// <param name="cancellationToken">Cancels clearing.</param>
    private void ClearOutsideImage(Span<uint> output, CancellationToken cancellationToken)
    {
        var width = Size.Width;
        var right = _visible.Left + _visible.Width;
        var top = _visible.Top * width;
        var bottom = (_visible.Top + _visible.Height) * width;
        output[..top].Clear();
        output[bottom..].Clear();
        if (_visible.Width == width)
        {
            return;
        }

        for (var offset = top; offset < bottom; offset += width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = output.Slice(offset, width);
            row[.._visible.Left].Clear();
            row[right..].Clear();
        }
    }

    /// <summary>Decodes RGB24 using the declared colour table.</summary>
    /// <param name="output">The packed RGB24 logical screen.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private void DecodeTableRedGreenBlue(scoped Span<GifRedGreenBlue24> output, CancellationToken cancellationToken)
    {
        var table = MemoryMarshal.Cast<byte, GifRedGreenBlue24>(_table);
        if (_mode == GifFirstImageReadMode.Strict || table.Length == GifColours.MaximumColours)
        {
            DecodePixels(output, table, cancellationToken);
            return;
        }

        Span<GifRedGreenBlue24> palette = stackalloc GifRedGreenBlue24[GifColours.MaximumColours];
        table.CopyTo(palette);
        palette[table.Length..].Fill(table[^1]);
        DecodePixels(output, palette, cancellationToken);
    }

    /// <summary>Decodes an image that has no local or global colour table.</summary>
    /// <param name="output">The packed RGB24 logical screen.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private void DecodeDefaultRedGreenBlue(scoped Span<GifRedGreenBlue24> output, CancellationToken cancellationToken)
    {
        Span<GifRedGreenBlue24> colours = stackalloc GifRedGreenBlue24[GifColours.MaximumColours];
        colours = colours[..(1 << _data.MinimumWidth)];
        GifColours.FillDefaultRedGreenBlue(colours);
        DecodePixels(output, colours, cancellationToken);
    }

    /// <summary>Decodes the colour indices directly into the requested pixel layout.</summary>
    /// <typeparam name="TPixel">The packed destination pixel type.</typeparam>
    /// <param name="destination">The packed logical screen.</param>
    /// <param name="palette">The active palette in the same layout.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private void DecodePixels<TPixel>(scoped Span<TPixel> destination, scoped ReadOnlySpan<TPixel> palette, CancellationToken cancellationToken)
        where TPixel : unmanaged
    {
        var pixels = new GifPixels<TPixel>(destination, palette, Size.Width, _frame, -1, _mode, cancellationToken);
        _ = GifLzw.Decode(_data.Blocks, _data.MinimumWidth, pixels, _mode);
    }
}
