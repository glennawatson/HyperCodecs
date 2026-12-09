// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Png;

/// <summary>Borrows the metadata and compressed samples of the default PNG or APNG image.</summary>
[DebuggerDisplay("{Size}, {ColorType}, {BitDepth} bits per sample")]
public readonly ref struct PngPackedImage
{
    /// <summary>The validated source, which must remain unchanged.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The owner when the source span borrows memory from a manager.</summary>
    private readonly MemoryManager<byte>? _sourceOwner;

    /// <summary>The source sample layout.</summary>
    private readonly PngHeader _header;

    /// <summary>The validated chunk locations.</summary>
    private readonly PngData _data;

    /// <summary>Initializes a new instance of the <see cref="PngPackedImage"/> struct.</summary>
    /// <param name="source">The complete PNG or APNG file.</param>
    /// <param name="sourceOwner">The optional owner of those bytes.</param>
    /// <param name="header">The source sample layout.</param>
    /// <param name="data">The validated chunk locations.</param>
    internal PngPackedImage(ReadOnlySpan<byte> source, MemoryManager<byte>? sourceOwner, PngHeader header, scoped in PngData data)
    {
        _source = source;
        _sourceOwner = sourceOwner;
        _header = header;
        _data = data;
    }

    /// <summary>Gets the image dimensions.</summary>
    public ImageSize Size => _header.Size;

    /// <summary>Gets the channel layout.</summary>
    public PngColorType ColorType => (PngColorType)_header.Color;

    /// <summary>Gets the number of bits per sample or palette index.</summary>
    public int BitDepth => _header.Depth;

    /// <summary>Gets the number of samples per pixel, including alpha when present.</summary>
    public int Channels => _header.Channels;

    /// <summary>Gets the packed size of one output row.</summary>
    public long RowBytes => _header.RowBytes(Size.Width);

    /// <summary>Gets the size of the complete raster without stride padding.</summary>
    /// <exception cref="InvalidDataException">The raster does not fit in a single span.</exception>
    public int ByteCount
    {
        get
        {
            var rowBytes = RowBytes;
            if (Size.Height == 0 || rowBytes > int.MaxValue / Size.Height)
            {
                throw new InvalidDataException("The packed PNG raster does not fit in a single buffer.");
            }

            return (int)rowBytes * Size.Height;
        }
    }

    /// <summary>Gets the borrowed PLTE payload as RGB8 triplets, or an empty span.</summary>
    public ReadOnlySpan<byte> Palette => _data.Palette.Data(_source);

    /// <summary>Gets the borrowed tRNS payload: palette opacity bytes or a big-endian grayscale or RGB key.</summary>
    public ReadOnlySpan<byte> Transparency => _data.Transparency.Data(_source);

    /// <summary>Gets the smallest output layout that preserves the image's colour and declared transparency.</summary>
    public PngRasterFormat RasterFormat => _header.Color switch
    {
        PngHeader.GrayAlpha or PngHeader.RedGreenBlueAlpha => PngRasterFormat.BlueGreenRedAlpha32,
        _ when !Transparency.IsEmpty => PngRasterFormat.BlueGreenRedAlpha32,
        PngHeader.Gray when BitDepth == 1 => PngRasterFormat.Bilevel1,
        PngHeader.Gray => PngRasterFormat.Gray8,
        _ => PngRasterFormat.RedGreenBlue24,
    };

    /// <summary>Gets the number of bytes in one row written by <see cref="DecodeRaster(Span{byte}, CancellationToken)"/>.</summary>
    /// <exception cref="InvalidDataException">A row does not fit in a span.</exception>
    public int RasterRowBytes => GetRasterRowBytes(RasterFormat);

    /// <summary>Gets the output byte count without stride padding.</summary>
    /// <exception cref="InvalidDataException">The output does not fit in a span.</exception>
    public int RasterByteCount => GetRasterLength((long)RasterRowBytes * Size.Height);

    /// <summary>Writes contiguous top-down rows at the original precision without applying the palette or transparency.</summary>
    /// <param name="destination">Receives packed rows, with high bits first and big-endian sixteen-bit samples.</param>
    /// <param name="cancellationToken">Cancels inflation and row reconstruction.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination cannot fit the packed samples.</exception>
    public void Decode(Span<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(RowBytes, int.MaxValue, nameof(destination));
        Decode(destination, (int)RowBytes, cancellationToken);
    }

    /// <summary>Writes packed original samples with an explicit row stride. Unused low bits in the last byte of a row are zero.</summary>
    /// <param name="destination">Receives packed rows. Padding between rows remains unchanged.</param>
    /// <param name="stride">The distance in bytes between row starts, at least the packed row length.</param>
    /// <param name="cancellationToken">Cancels inflation and row reconstruction.</param>
    /// <exception cref="InvalidOperationException">The image was not opened from a PNG source.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the encoded source.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The stride or destination is too short.</exception>
    /// <exception cref="InvalidDataException">The compressed image data is invalid.</exception>
    public void Decode(Span<byte> destination, int stride, CancellationToken cancellationToken)
    {
        destination = ValidateDestination(destination, stride, RowBytes, cancellationToken);
        var output = new PngDecodedRaster(_header, stride, 0, PngRowMode.Packed, Palette.Length / PngData.PaletteStride);
        PngRowInflater.DecodeBorrowed(_source, in _data, destination, in output, [], cancellationToken);
        GC.KeepAlive(_sourceOwner);
    }

    /// <summary>Writes top-down rows in the selected raster format without colour management.</summary>
    /// <param name="destination">Receives the raster with no padding between rows.</param>
    /// <param name="cancellationToken">Cancels inflation and row reconstruction.</param>
    /// <remarks>Sixteen-bit samples are reduced to their high byte after testing any full-precision transparency key.</remarks>
    public void DecodeRaster(Span<byte> destination, CancellationToken cancellationToken)
    {
        var format = RasterFormat;
        DecodeRaster(destination, GetRasterRowBytes(format), format, cancellationToken);
    }

    /// <summary>Writes the selected raster format into top-down rows with optional stride padding.</summary>
    /// <param name="destination">Receives the raster. Padding between rows is left unchanged.</param>
    /// <param name="stride">The distance in bytes between row starts, at least <see cref="RasterRowBytes"/>.</param>
    /// <param name="cancellationToken">Cancels inflation and row reconstruction.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DecodeRaster(Span<byte> destination, int stride, CancellationToken cancellationToken) =>
        DecodeRaster(destination, stride, RasterFormat, cancellationToken);

    /// <summary>Checks a row or raster length before narrowing to the span index type.</summary>
    /// <param name="length">The required byte count.</param>
    /// <returns>The validated length.</returns>
    /// <exception cref="InvalidDataException">The output does not fit in one span.</exception>
    private static int GetRasterLength(long length) => length <= int.MaxValue
        ? (int)length
        : throw new InvalidDataException("The packed PNG raster does not fit in a single buffer.");

    /// <summary>Decodes directly in the requested byte layout, using the raw path when it already matches.</summary>
    /// <param name="destination">The caller's output buffer.</param>
    /// <param name="stride">The row stride in bytes.</param>
    /// <param name="format">The selected raster layout.</param>
    /// <param name="token">Cancels decoding.</param>
    private void DecodeRaster(Span<byte> destination, int stride, PngRasterFormat format, CancellationToken token)
    {
        var mode = RasterMode(format);
        if (mode == PngRowMode.Packed)
        {
            Decode(destination, stride, token);
            return;
        }

        destination = ValidateDestination(destination, stride, GetRasterRowBytes(format), token);
        var alpha = Transparency;
        Span<uint> palette = _header.Color == PngHeader.Indexed ? stackalloc uint[PngData.MaximumPaletteEntries] : [];
        palette = PngImage.BuildPalette(_source, _header, in _data, alpha, palette);
        var output = new PngDecodedRaster(_header, stride, PngPixelFormat.ColorKey(alpha, _header), mode, palette.Length);
        PngRowInflater.DecodeBorrowed(_source, in _data, destination, in output, palette, token);
        GC.KeepAlive(_sourceOwner);
    }

    /// <summary>Determines how a reconstructed scanline reaches the selected raster.</summary>
    /// <param name="format">The selected raster layout.</param>
    /// <returns>The row write mode, which can use the raw sample copy.</returns>
    private PngRowMode RasterMode(PngRasterFormat format) => format switch
    {
        PngRasterFormat.Bilevel1 => PngRowMode.Packed,
        PngRasterFormat.Gray8 => BitDepth == PngHeader.ByteBits ? PngRowMode.Packed : PngRowMode.Gray8,
        PngRasterFormat.RedGreenBlue24 => _header.Color == PngHeader.RedGreenBlue && BitDepth == PngHeader.ByteBits ? PngRowMode.Packed : PngRowMode.RedGreenBlue24,
        _ => PngRowMode.BlueGreenRedAlpha32,
    };

    /// <summary>Checks the output bounds shared by the raw and converted scanline paths.</summary>
    /// <param name="destination">The full caller-owned destination.</param>
    /// <param name="stride">The distance between rows.</param>
    /// <param name="rowBytes">The bytes written in one complete row.</param>
    /// <param name="token">Cancels decoding before reading or writing.</param>
    /// <returns>The bounded output span.</returns>
    /// <exception cref="InvalidOperationException">No PNG source was opened.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the encoded source.</exception>
    private Span<byte> ValidateDestination(Span<byte> destination, int stride, long rowBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_source.IsEmpty)
        {
            throw new InvalidOperationException("No PNG source was opened.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan((long)stride, rowBytes, nameof(stride));
        var length = ((long)stride * (Size.Height - 1)) + rowBytes;
        ArgumentOutOfRangeException.ThrowIfLessThan((long)destination.Length, length, nameof(destination));
        destination = destination[..(int)length];
        if (_source.Overlaps(destination))
        {
            throw new ArgumentException("The PNG source and output rows must not overlap.", nameof(destination));
        }

        return destination;
    }

    /// <summary>Measures a full row in the selected byte layout.</summary>
    /// <param name="format">The selected output format.</param>
    /// <returns>The packed row length.</returns>
    private int GetRasterRowBytes(PngRasterFormat format) => format switch
    {
        PngRasterFormat.Bilevel1 => GetRasterLength(RowBytes),
        PngRasterFormat.Gray8 => Size.Width,
        PngRasterFormat.RedGreenBlue24 => GetRasterLength((long)Size.Width * PackedRedGreenBlueSamples.PixelBytes),
        _ => GetRasterLength((long)Size.Width * ImageSize.PixelBytes),
    };
}
