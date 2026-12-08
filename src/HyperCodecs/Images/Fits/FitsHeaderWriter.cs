// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Text;
using System.Globalization;

namespace HyperCodecs.Images.Fits;

/// <summary>Writes primary and IMAGE headers according to FITS sections 4.4 and 7.1.</summary>
internal static class FitsHeaderWriter
{
    /// <summary>Writes the mandatory cards, calibration, END and space padding.</summary>
    /// <param name="destination">The FITS output buffer writer.</param>
    /// <param name="axes">The image axes in FITS storage order.</param>
    /// <param name="type">The stored sample type.</param>
    /// <param name="scaling">The calibration to record.</param>
    /// <param name="extension">Whether to write an IMAGE extension header.</param>
    /// <param name="cancellationToken">Cancels header writing.</param>
    internal static void Write(
        IBufferWriter<byte> destination,
        ReadOnlySpan<int> axes,
        FitsSampleType type,
        in FitsScaling scaling,
        bool extension,
        CancellationToken cancellationToken)
    {
        const int PrimaryCards = 5;
        const int ExtensionCards = 6;
        cancellationToken.ThrowIfCancellationRequested();
        var cards = (extension ? ExtensionCards : PrimaryCards) + axes.Length + CountScalingCards(scaling);
        var length = (int)FitsFraming.Padded(cards * FitsFraming.CardBytes);
        var header = destination.GetSpan(length)[..length];
        header.Fill(FitsFraming.Space);

        if (extension)
        {
            "'IMAGE   '"u8.CopyTo(ValueCard(ref header, "XTENSION"u8));
        }
        else
        {
            WriteTrue(ref header, "SIMPLE  "u8);
        }

        WriteInteger(ref header, "BITPIX  "u8, (int)type);
        WriteInteger(ref header, "NAXIS   "u8, axes.Length);
        WriteAxisCards(ref header, axes, "NAXIS"u8, cancellationToken);
        WriteFramingCards(ref header, extension);
        WriteScalingCards(ref header, scaling);
        "END"u8.CopyTo(header);
        destination.Advance(length);
    }

    /// <summary>Writes the row-tiled BINTABLE header from the image compression convention.</summary>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="axes">The original image dimensions.</param>
    /// <param name="image">The logical and physical metadata of the compressed image.</param>
    /// <param name="cancellationToken">Cancels header writing.</param>
    internal static void WriteTiled(IBufferWriter<byte> destination, ReadOnlySpan<int> axes, in FitsTileWriteInformation image, CancellationToken cancellationToken)
    {
        const int FixedCards = 16;
        const int TableRank = 2;
        const int CodecParameterCards = 4;
        var parameters = image.Compression is FitsTileCompression.Rice or FitsTileCompression.HCompress ? CodecParameterCards : 0;
        var cards = FixedCards + parameters + axes.Length + CountScalingCards(image.Scaling) + CountQuantizationCards(image.Quantization);
        var length = (int)FitsFraming.Padded(cards * FitsFraming.CardBytes);
        var header = destination.GetSpan(length)[..length];
        header.Fill(FitsFraming.Space);
        "'BINTABLE'"u8.CopyTo(ValueCard(ref header, "XTENSION"u8));
        WriteInteger(ref header, "BITPIX  "u8, (int)FitsSampleType.UnsignedByte);
        WriteInteger(ref header, "NAXIS   "u8, TableRank);
        WriteInteger(ref header, "NAXIS1  "u8, image.RowBytes);
        WriteInteger(ref header, "NAXIS2  "u8, image.Rows);
        WriteInteger(ref header, "PCOUNT  "u8, image.HeapBytes);
        WriteInteger(ref header, "GCOUNT  "u8, 1);
        WriteTileColumns(ref header, image);
        WriteTrue(ref header, "ZIMAGE  "u8);
        WriteTileCodec(ref header, image);
        WriteInteger(ref header, "ZBITPIX "u8, (int)image.Type);
        WriteInteger(ref header, "ZNAXIS  "u8, axes.Length);
        WriteAxisCards(ref header, axes, "ZNAXIS"u8, cancellationToken);
        if (axes.Length >= TableRank)
        {
            WriteInteger(ref header, "ZTILE2  "u8, image.TileHeight);
        }

        WriteScalingCards(ref header, image.Scaling);
        "END"u8.CopyTo(header);
        destination.Advance(length);
    }

    /// <summary>Writes the tile data and optional quantization columns from section 3.</summary>
    /// <param name="header">The unwritten cards.</param>
    /// <param name="image">The logical tile metadata.</param>
    private static void WriteTileColumns(ref Span<byte> header, in FitsTileWriteInformation image)
    {
        const int QuantizedColumns = 4;
        WriteInteger(ref header, "TFIELDS "u8, image.Quantization.HasValue ? QuantizedColumns : 1);
        "'COMPRESSED_DATA'"u8.CopyTo(ValueCard(ref header, "TTYPE1  "u8));
        var form = image.Compression == FitsTileCompression.Plio ? "'1PI     '"u8 : "'1PB     '"u8;
        form.CopyTo(ValueCard(ref header, "TFORM1  "u8));
        if (image.Quantization is not { } options)
        {
            return;
        }

        "'GZIP_COMPRESSED_DATA'"u8.CopyTo(ValueCard(ref header, "TTYPE2  "u8));
        "'1PB     '"u8.CopyTo(ValueCard(ref header, "TFORM2  "u8));
        "'ZSCALE  '"u8.CopyTo(ValueCard(ref header, "TTYPE3  "u8));
        "'1D      '"u8.CopyTo(ValueCard(ref header, "TFORM3  "u8));
        "'ZZERO   '"u8.CopyTo(ValueCard(ref header, "TTYPE4  "u8));
        "'1D      '"u8.CopyTo(ValueCard(ref header, "TFORM4  "u8));
        WriteQuantization(ref header, options);
    }

    /// <summary>Gets the quoted ZCMPTYPE value for a compression method.</summary>
    /// <param name="compression">The compression method.</param>
    /// <returns>The padded quoted algorithm name.</returns>
    private static ReadOnlySpan<byte> CodecName(FitsTileCompression compression)
    {
        if (compression == FitsTileCompression.HCompress)
        {
            return "'HCOMPRESS_1'"u8;
        }

        if (compression == FitsTileCompression.Plio)
        {
            return "'PLIO_1  '"u8;
        }

        if (compression == FitsTileCompression.Rice)
        {
            return "'RICE_1  '"u8;
        }

        return compression == FitsTileCompression.Gzip ? "'GZIP_1  '"u8 : "'GZIP_2  '"u8;
    }

    /// <summary>Writes the primary codec and its parameters from section 6.</summary>
    /// <param name="header">The unwritten cards.</param>
    /// <param name="image">The logical tile metadata.</param>
    private static void WriteTileCodec(ref Span<byte> header, in FitsTileWriteInformation image)
    {
        CodecName(image.Compression).CopyTo(ValueCard(ref header, "ZCMPTYPE"u8));
        if (image.Compression == FitsTileCompression.Rice)
        {
            WriteRiceCards(ref header, image.Quantization.HasValue ? FitsSampleType.Int32 : image.Type);
        }
        else if (image.Compression == FitsTileCompression.HCompress)
        {
            WriteHCompressCards(ref header, image.HCompressScale);
        }
    }

    /// <summary>Records the floating-point reconstruction method from section 4.</summary>
    /// <param name="header">The unwritten cards.</param>
    /// <param name="options">The dither method selected by the caller.</param>
    private static void WriteQuantization(ref Span<byte> header, FitsQuantizedEncodingOptions options)
    {
        var method = options switch
        {
            { DitherSeed: 0 } => "'NO_DITHER'"u8,
            { PreserveZero: true } => "'SUBTRACTIVE_DITHER_2'"u8,
            _ => "'SUBTRACTIVE_DITHER_1'"u8,
        };
        method.CopyTo(ValueCard(ref header, "ZQUANTIZ"u8));
        WriteInteger(ref header, "ZBLANK  "u8, FitsQuantizedTileEncoder.Undefined);
        if (options.DitherSeed != 0)
        {
            WriteInteger(ref header, "ZDITHER0"u8, options.DitherSeed);
        }
    }

    /// <summary>Counts quantization column and keyword cards.</summary>
    /// <param name="options">The quantization method, if used.</param>
    /// <returns>The required number of additional cards.</returns>
    private static int CountQuantizationCards(FitsQuantizedEncodingOptions? options)
    {
        const int FixedQuantizationCards = 8;
        return options switch
        {
            null => 0,
            { DitherSeed: 0 } => FixedQuantizationCards,
            _ => FixedQuantizationCards + 1,
        };
    }

    /// <summary>Records the HCOMPRESS options from section 6.4.</summary>
    /// <param name="header">The unwritten cards.</param>
    /// <param name="scale">The absolute quantization step, recorded as a negative value when lossy.</param>
    private static void WriteHCompressCards(ref Span<byte> header, int scale)
    {
        "'SCALE   '"u8.CopyTo(ValueCard(ref header, "ZNAME1  "u8));
        WriteInteger(ref header, "ZVAL1   "u8, scale > 1 ? -scale : 0);
        "'SMOOTH  '"u8.CopyTo(ValueCard(ref header, "ZNAME2  "u8));
        WriteInteger(ref header, "ZVAL2   "u8, 0);
    }

    /// <summary>Writes the Rice block and sample widths from the convention's section 6.1.</summary>
    /// <param name="header">The unwritten cards.</param>
    /// <param name="type">The native sample type.</param>
    private static void WriteRiceCards(ref Span<byte> header, FitsSampleType type)
    {
        "'BLOCKSIZE'"u8.CopyTo(ValueCard(ref header, "ZNAME1  "u8));
        WriteInteger(ref header, "ZVAL1   "u8, FitsRiceFormat.DefaultBlockSize);
        "'BYTEPIX '"u8.CopyTo(ValueCard(ref header, "ZNAME2  "u8));
        WriteInteger(ref header, "ZVAL2   "u8, FitsSampleStorage.Width(type));
    }

    /// <summary>Counts calibration values that differ from the defaults.</summary>
    /// <param name="scaling">The image calibration.</param>
    /// <returns>The required number of cards.</returns>
    private static int CountScalingCards(in FitsScaling scaling) =>
        (scaling.Scale is 1 ? 0 : 1) + (scaling.Zero is 0 ? 0 : 1) + (scaling.Blank.HasValue ? 1 : 0);

    /// <summary>Writes the dynamic NAXISn names and their lengths.</summary>
    /// <param name="header">The unwritten cards to advance.</param>
    /// <param name="axes">The extent of each axis.</param>
    /// <param name="prefix">The keyword prefix, excluding the axis number.</param>
    /// <param name="cancellationToken">Cancels axis writing.</param>
    private static void WriteAxisCards(ref Span<byte> header, ReadOnlySpan<int> axes, ReadOnlySpan<byte> prefix, CancellationToken cancellationToken)
    {
        Span<byte> keyword = stackalloc byte[FitsFraming.KeywordBytes];
        prefix.CopyTo(keyword);

        for (var axis = 0; axis < axes.Length; axis++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            keyword[prefix.Length..].Fill(FitsFraming.Space);

            // Callers cap the axis count at 999 for NAXISn and 99 for ZNAXISn, so the number always fits the eight-byte keyword.
            _ = Utf8Formatter.TryFormat(axis + 1, keyword[prefix.Length..], out _);

            WriteInteger(ref header, keyword, axes[axis]);
        }
    }

    /// <summary>Writes EXTEND for a primary or the required counts for IMAGE.</summary>
    /// <param name="header">The unwritten cards to advance.</param>
    /// <param name="extension">Whether to write the IMAGE extension cards.</param>
    private static void WriteFramingCards(ref Span<byte> header, bool extension)
    {
        if (extension)
        {
            WriteInteger(ref header, "PCOUNT  "u8, 0);
            WriteInteger(ref header, "GCOUNT  "u8, 1);
        }
        else
        {
            WriteTrue(ref header, "EXTEND  "u8);
        }
    }

    /// <summary>Writes the non-default BSCALE, BZERO, and BLANK values.</summary>
    /// <param name="header">The unwritten cards to advance.</param>
    /// <param name="scaling">The header calibration.</param>
    private static void WriteScalingCards(ref Span<byte> header, in FitsScaling scaling)
    {
        if (scaling.Scale is not 1)
        {
            WriteReal(ref header, "BSCALE  "u8, scaling.Scale);
        }

        if (scaling.Zero is not 0)
        {
            WriteReal(ref header, "BZERO   "u8, scaling.Zero);
        }

        if (scaling.Blank is { } blank)
        {
            WriteInteger(ref header, "BLANK   "u8, blank);
        }
    }

    /// <summary>Places the FITS true marker at column 30.</summary>
    /// <param name="header">The unwritten cards to advance.</param>
    /// <param name="keyword">The padded keyword field.</param>
    private static void WriteTrue(ref Span<byte> header, ReadOnlySpan<byte> keyword) =>
        ValueCard(ref header, keyword)[FitsFraming.ValueEnd - FitsFraming.ValueStart - 1] = (byte)'T';

    /// <summary>Right-aligns an integer within the fixed value columns.</summary>
    /// <param name="header">The unwritten cards to advance.</param>
    /// <param name="keyword">The padded keyword field.</param>
    /// <param name="value">The integer to write.</param>
    private static void WriteInteger(ref Span<byte> header, scoped ReadOnlySpan<byte> keyword, long value)
    {
        const int FixedBytes = FitsFraming.ValueEnd - FitsFraming.ValueStart;
        Span<byte> number = stackalloc byte[FixedBytes];

        // A long has at most twenty characters including its sign, which fills the value field exactly.
        _ = Utf8Formatter.TryFormat(value, number, out var written);

        number[..written].CopyTo(ValueCard(ref header, keyword)[(FixedBytes - written)..]);
    }

    /// <summary>Writes a finite real in free format without reducing precision.</summary>
    /// <param name="header">The unwritten cards to advance.</param>
    /// <param name="keyword">The padded keyword field.</param>
    /// <param name="value">The finite real to write.</param>
    private static void WriteReal(ref Span<byte> header, ReadOnlySpan<byte> keyword, double value)
    {
        // The longest G17 text of a double is 24 characters, well inside the 70-character value field.
        _ = value.TryFormat(ValueCard(ref header, keyword), out _, "G17", CultureInfo.InvariantCulture);
    }

    /// <summary>Writes a value card's fixed keyword and value indicator.</summary>
    /// <param name="header">The unwritten cards to advance.</param>
    /// <param name="keyword">The padded keyword field.</param>
    /// <returns>The writable value field.</returns>
    private static Span<byte> ValueCard(ref Span<byte> header, scoped ReadOnlySpan<byte> keyword)
    {
        var card = header[..FitsFraming.CardBytes];
        header = header[FitsFraming.CardBytes..];
        keyword.CopyTo(card);
        "= "u8.CopyTo(card[FitsFraming.KeywordBytes..]);
        return card[FitsFraming.ValueStart..];
    }
}
