// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks PDF fax row framing, EOD and packed sample polarity.</summary>
public sealed class CcittPdfFaxDecoderTests
{
    /// <summary>The visible pixels in a complete byte.</summary>
    private const int BytePixels = 8;

    /// <summary>The bytes in a packed row between nine and sixteen pixels wide.</summary>
    private const int RasterRowBytes = 2;

    /// <summary>Checks known one-dimensional codewords without any EOL pattern.</summary>
    /// <param name="aligned">Whether each row is byte-aligned.</param>
    /// <param name="bytes">The known T.4 transmission bits, padded to bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The row count and native white samples.</returns>
    [Test]
    [Arguments(false, "9CC0")]
    [Arguments(true, "9898")]
    public async Task DecodePdf_UnmarkedGroup3_ProducesWhiteRows(bool aligned, string bytes, CancellationToken cancellationToken)
    {
        const int Rows = 2;
        var options = new CcittPdfFaxOptions(new(BytePixels, Rows), 0, false, aligned, false, false);
        var destination = new byte[Rows];
        var rows = CcittFax.DecodePdf(Convert.FromHexString(bytes), destination, options, cancellationToken);
        await Assert.That(rows).IsEqualTo(Rows);
        await Assert.That(Convert.ToHexString(destination)).IsEqualTo("FFFF");
    }

    /// <summary>Checks that EOFB wins over the available raster and does not change trailing rows.</summary>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    /// <returns>The early termination and buffer assertions.</returns>
    [Test]
    public async Task DecodePdf_EarlyEofb_StopsBeforeUnusedRows(CancellationToken cancellationToken)
    {
        const int Capacity = 3;
        const byte Sentinel = 0xB7;
        var options = new CcittPdfFaxOptions(new(BytePixels, Capacity), -1, false, false, true, false);
        var destination = new byte[Capacity];
        destination.AsSpan().Fill(Sentinel);
        var rows = CcittFax.DecodePdf([0x80, 0x08, 0, 0x80], destination, options, cancellationToken);
        await Assert.That(rows).IsEqualTo(1);
        await Assert.That(Convert.ToHexString(destination)).IsEqualTo("FFB7B7");
    }

    /// <summary>Checks alignment around the end of short mixed-mode scan lines.</summary>
    /// <param name="cancellationToken">Cancels the encode and decode.</param>
    /// <returns>The row count and visible packed samples.</returns>
    [Test]
    public async Task DecodePdf_AlignedShortMixedRows_PreservesSamples(CancellationToken cancellationToken)
    {
        const int Width = 2;
        const int Rows = 5;
        const int Mixed = 4;
        const int Seed = -40_144;
        var options = new CcittPdfFaxOptions(new(Width, Rows), Mixed, true, true, true, true);
        var pixels = new byte[options.PackedByteCount];
        new SeededRandom(Seed).NextBytes(pixels);
        var encoded = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf(pixels, options, encoded, cancellationToken);
        var output = new byte[pixels.Length];
        var count = CcittFax.DecodePdf(encoded.WrittenSpan, output, options, cancellationToken);
        const byte Visible = 0xC0;
        for (var row = 0; row < pixels.Length; row++)
        {
            pixels[row] &= Visible;
        }

        await Assert.That(count).IsEqualTo(Rows);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(Convert.ToHexString(pixels));
    }

    /// <summary>Checks that required EOL and EOFB are not silently ignored.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The framing rejection assertions.</returns>
    [Test]
    public async Task DecodePdf_MissingRequiredDelimiter_RejectsTheStream(CancellationToken cancellationToken)
    {
        var endOfLine = new CcittPdfFaxOptions(new(BytePixels, 1), 0, true, false, false, true);
        var endOfBlock = new CcittPdfFaxOptions(endOfLine.Size, -1, false, false, true, true);
        var output = new byte[1];
        await Assert.That(() => CcittFax.DecodePdf([0x98], output, endOfLine, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => CcittFax.DecodePdf([0x80], output, endOfBlock, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => CcittFax.DecodePdf([0, 0, 0], output, endOfLine, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks recovery from omitted line and block markers and a first mixed row using the white reference.</summary>
    /// <param name="coding">The PDF fax coding scheme.</param>
    /// <param name="encoded">One white row, without a line or block marker.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The preserved row and trailing white fill assertions.</returns>
    [Test]
    [Arguments(-1, (byte)0x80)]
    [Arguments(0, (byte)0x98)]
    [Arguments(1, (byte)0x40)]
    public async Task DecodePdf_CompatibleMissingMarkers_FillsTrailingRows(int coding, byte encoded, CancellationToken token)
    {
        const int Capacity = 3;
        var options = new CcittPdfFaxOptions(new(BytePixels, Capacity), coding, true, false, true, false);
        var output = new byte[options.PackedByteCount];
        await Assert.That(() => CcittFax.DecodePdf([encoded], output, options, token)).Throws<InvalidDataException>();
        var rows = CcittFax.DecodePdf([encoded], output, options, CcittPdfFaxReadMode.Compatible, token);
        await Assert.That(rows).IsEqualTo(1);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("FFFFFF");
    }

    /// <summary>Checks that an incomplete Group 3 line retains its decoded black run and fills the rest with white.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The partial row and trailing row comparisons.</returns>
    [Test]
    public async Task DecodePdf_CompatiblePartialRow_KeepsItsDecodedPrefix(CancellationToken token)
    {
        const int Height = 2;
        var options = new CcittPdfFaxOptions(new(BytePixels + BytePixels, Height), 0, false, false, true, true);
        byte[] source = [0x35, 0x14];
        var output = new byte[options.PackedByteCount];
        output.AsSpan().Fill(byte.MaxValue);
        await Assert.That(() => CcittFax.DecodePdf(source, output, options, token)).Throws<InvalidDataException>();
        var rows = CcittFax.DecodePdf(source, output, options, CcittPdfFaxReadMode.Compatible, token);
        await Assert.That(rows).IsEqualTo(1);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("FF000000");
    }

    /// <summary>Checks clipping and white extension without changing the differential reference line.</summary>
    /// <param name="width">The image dictionary's width.</param>
    /// <param name="expected">The packed visible rows, including the final white row.</param>
    /// <param name="token">Cancels encoding and decode.</param>
    /// <returns>The row count and entire raster comparison.</returns>
    [Test]
    [Arguments(5, "A8A8F8")]
    [Arguments(11, "AA60AA60FFE0")]
    public async Task DecodePdfRaster_DifferentColumnCount_ProjectsTheVisibleSamples(int width, string expected, CancellationToken token)
    {
        const int EncodedWidth = 9;
        const int EncodedHeight = 2;
        const int RasterHeight = EncodedHeight + 1;
        var options = new CcittPdfFaxOptions(new(EncodedWidth, EncodedHeight), -1, false, false, false, false);
        var encoded = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf([0xAA, 0, 0xAA, 0], options, encoded, token);
        var output = new byte[Convert.FromHexString(expected).Length];
        var rows = CcittFax.DecodePdfRaster(encoded.WrittenSpan, output, options, new(width, RasterHeight), token);
        await Assert.That(rows).IsEqualTo(EncodedHeight);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
    }

    /// <summary>Distinguishes final zero fill from malformed padding and overlapping storage.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The row count and malformed-input assertions.</returns>
    [Test]
    public async Task DecodePdf_AlignedRows_RejectsDataInPadding(CancellationToken cancellationToken)
    {
        const int Capacity = 2;
        var options = new CcittPdfFaxOptions(new(BytePixels, Capacity), 0, false, true, false, true);
        var output = new byte[Capacity];
        var rows = CcittFax.DecodePdf([0x98], output, options, cancellationToken);
        await Assert.That(rows).IsEqualTo(1);
        await Assert.That(() => CcittFax.DecodePdf([0x9E, 0x98], output, options, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => CcittFax.DecodePdf(output, output, options, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Finishes a T.6 literal code after reaching the last output sample.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The black pixel and row count assertions.</returns>
    [Test]
    public async Task DecodePdf_FinalLiteralExit_CompletesTheRow(CancellationToken cancellationToken)
    {
        var options = new CcittPdfFaxOptions(new(BytePixels, 1), -1, false, false, false, true);
        var output = new byte[1];
        var rows = CcittFax.DecodePdf([0x03, 0xFF, 0xC0, 0x80], output, options, cancellationToken);
        await Assert.That(rows).IsEqualTo(1);
        await Assert.That(output[0]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Checks that a raster with the same width as the coded rows is decoded in place and padded with white rows.</summary>
    /// <param name="token">Cancels encoding and decode.</param>
    /// <returns>The row count and entire raster comparison.</returns>
    [Test]
    public async Task DecodePdfRaster_SameColumnCount_DecodesAndFillsMissingRows(CancellationToken token)
    {
        const int Height = 2;
        const int RasterHeight = Height + 1;
        var options = new CcittPdfFaxOptions(new(BytePixels, Height), -1, false, false, false, false);
        var encoded = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf([0xAA, 0x55], options, encoded, token);
        var output = new byte[RasterHeight];
        var rows = CcittFax.DecodePdfRaster(encoded.WrittenSpan, output, options, new(BytePixels, RasterHeight), token);
        await Assert.That(rows).IsEqualTo(Height);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("AA55FF");
    }

    /// <summary>Checks that a raster decode refuses a destination that overlaps the coded stream.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The argument assertion.</returns>
    [Test]
    public async Task DecodePdfRaster_OverlappingDestination_Throws(CancellationToken token)
    {
        var options = new CcittPdfFaxOptions(new(BytePixels, 1), 0, false, false, false, false);
        var shared = new byte[2];
        await Assert.That(() => CcittFax.DecodePdfRaster(shared, shared, options, new(BytePixels, 1), token)).Throws<ArgumentException>();
    }

    /// <summary>Checks that an empty stream decodes no rows when the raster width differs from the coded width.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The row count and white fill assertions.</returns>
    [Test]
    public async Task DecodePdfRaster_EmptyStreamWithDifferentWidth_FillsWhite(CancellationToken token)
    {
        const int EncodedWidth = 9;
        const int Width = 5;
        const int Height = 2;
        var options = new CcittPdfFaxOptions(new(EncodedWidth, Height), 0, false, false, false, false);
        var output = new byte[Height];
        var rows = CcittFax.DecodePdfRaster([], output, options, new(Width, Height), token);
        await Assert.That(rows).IsEqualTo(0);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("F8F8");
    }

    /// <summary>Checks that a cut-off row keeps its decoded prefix when the raster width differs from the coded width.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The row count and the projected raster assertions.</returns>
    [Test]
    public async Task DecodePdfRaster_PartialRowWithDifferentWidth_KeepsTheProjectedPrefix(CancellationToken token)
    {
        const int EncodedWidth = BytePixels + BytePixels;
        const int Width = 12;
        const int Height = 2;
        var options = new CcittPdfFaxOptions(new(EncodedWidth, Height), 0, false, false, true, true);
        var output = new byte[Height * RasterRowBytes];
        var rows = CcittFax.DecodePdfRaster([0x35, 0x14], output, options, new(Width, Height), token);
        await Assert.That(rows).IsEqualTo(1);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("FF000000");
    }

    /// <summary>Checks that extending a narrow row supplies white in the polarity of the destination.</summary>
    /// <param name="token">Cancels encoding and decode.</param>
    /// <returns>The row count and entire raster comparison.</returns>
    [Test]
    public async Task DecodePdfRaster_WiderRasterBlackIsOne_ExtendsWithZeroBits(CancellationToken token)
    {
        const int EncodedWidth = 9;
        const int Height = 2;
        const int Width = 11;
        var options = new CcittPdfFaxOptions(new(EncodedWidth, Height), -1, false, false, false, true);
        var encoded = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf([0xAA, 0, 0xAA, 0], options, encoded, token);
        var output = new byte[Height * RasterRowBytes];
        var rows = CcittFax.DecodePdfRaster(encoded.WrittenSpan, output, options, new(Width, Height), token);
        await Assert.That(rows).IsEqualTo(Height);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("AA00AA00");
    }

    /// <summary>Checks that the end-of-block marker stops a compatible decode before the declared rows, for each coding.</summary>
    /// <param name="encodingScheme">The PDF fax coding scheme.</param>
    /// <param name="endOfLine">Whether rows carry an end-of-line code.</param>
    /// <param name="aligned">Whether rows are byte aligned.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The row count and white fill assertions.</returns>
    [Test]
    [Arguments(-1, false, false)]
    [Arguments(0, false, false)]
    [Arguments(0, true, false)]
    [Arguments(0, true, true)]
    [Arguments(2, true, false)]
    [Arguments(2, true, true)]
    public async Task DecodePdf_CompatibleEndOfBlockBeforeLastRow_FillsRemainingRowsWhite(int encodingScheme, bool endOfLine, bool aligned, CancellationToken token)
    {
        const int Written = 2;
        const int Capacity = 4;
        var written = new CcittPdfFaxOptions(new(BytePixels, Written), encodingScheme, endOfLine, aligned, true, false);
        var encoded = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf([0x0F, 0xF0], written, encoded, token);
        var capacity = written with { Size = new(BytePixels, Capacity) };
        var output = new byte[Capacity];
        var rows = CcittFax.DecodePdf(encoded.WrittenSpan, output, capacity, CcittPdfFaxReadMode.Compatible, token);
        await Assert.That(rows).IsEqualTo(Written);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("0FF0FFFF");
    }

    /// <summary>Checks that an uncompressed run that fills one Group 4 row carries into the next row in compatible reading.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The row count and black pixel assertions.</returns>
    [Test]
    public async Task DecodePdf_CompatibleLiteralAcrossRows_ContinuesIntoTheNextRow(CancellationToken token)
    {
        const int Height = 2;
        var options = new CcittPdfFaxOptions(new(BytePixels, Height), -1, false, false, false, false);
        var output = new byte[Height];
        var rows = CcittFax.DecodePdf([0x03, 0xFF, 0xC0, 0xB0], output, options, CcittPdfFaxReadMode.Compatible, token);
        await Assert.That(rows).IsEqualTo(Height);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("0000");
    }

    /// <summary>Exercises each combination of scan-line and stream-end options on generated images.</summary>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    [Test]
    public void DecodePdf_GeneratedFraming_PreservesEveryVisibleSample(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 177;
        const int MaximumRows = 14;
        const int MaximumEncodingScheme = 5;
        const int Cases = 260;
        var size = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumRows], static (width, height) => new ImageSize(width, height));
        var framing = Gen.Select(
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            static (endOfLine, align, endOfBlock, black) => new Framing(endOfLine, align, endOfBlock, black));
        Gen.Select(size, Gen.Int[-1, MaximumEncodingScheme], framing, Gen.Int, static (raster, encodingScheme, flags, seed) => new Sample(raster, encodingScheme, flags, seed))
            .Sample(sample => RoundTrip(sample, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Compares visible bits and checks deterministic output padding.</summary>
    /// <param name="sample">The generated image and framing.</param>
    /// <param name="cancellationToken">Cancels coding and decoding.</param>
    /// <returns>Whether the full raster was recovered.</returns>
    private static bool RoundTrip(Sample sample, CancellationToken cancellationToken)
    {
        var (size, encodingScheme, flags, seed) = sample;
        var options = new CcittPdfFaxOptions(size, encodingScheme, flags.EndOfLine, flags.Align, flags.EndOfBlock, flags.BlackIsOne);
        var input = new byte[options.PackedByteCount];
        new SeededRandom(seed).NextBytes(input);
        var encoded = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf(input, options, encoded, cancellationToken);
        var decoded = new byte[input.Length];
        var rows = CcittFax.DecodePdf(encoded.WrittenSpan, decoded, options, cancellationToken);
        var recovered = new byte[input.Length];
        var compatibleRows = CcittFax.DecodePdf(encoded.WrittenSpan, recovered, options, CcittPdfFaxReadMode.Compatible, cancellationToken);
        var stride = options.Layout.RowBytes;
        var tailMask = (byte)(byte.MaxValue << ((-size.Width) & (BytePixels - 1)));
        for (var offset = stride - 1; offset < input.Length; offset += stride)
        {
            input[offset] &= tailMask;
        }

        return rows == size.Height && compatibleRows == rows && decoded.AsSpan().SequenceEqual(input) && recovered.AsSpan().SequenceEqual(input);
    }

    /// <summary>Generated PDF stream parameters.</summary>
    /// <param name="EndOfLine">Whether to mark rows with EOL.</param>
    /// <param name="Align">Whether to use byte-aligned lines.</param>
    /// <param name="EndOfBlock">Whether to append RTC or EOFB.</param>
    /// <param name="BlackIsOne">Whether set samples represent black.</param>
    private readonly record struct Framing(bool EndOfLine, bool Align, bool EndOfBlock, bool BlackIsOne);

    /// <summary>The generated packed page inputs.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="EncodingScheme">The PDF coding scheme.</param>
    /// <param name="Flags">The framing controls.</param>
    /// <param name="Seed">The sample generator seed.</param>
    private readonly record struct Sample(ImageSize Size, int EncodingScheme, Framing Flags, int Seed);
}
