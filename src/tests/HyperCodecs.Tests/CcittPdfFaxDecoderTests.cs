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
        var eol = new CcittPdfFaxOptions(new(BytePixels, 1), 0, true, false, false, true);
        var eob = new CcittPdfFaxOptions(eol.Size, -1, false, false, true, true);
        var output = new byte[1];
        await Assert.That(() => CcittFax.DecodePdf([0x98], output, eol, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => CcittFax.DecodePdf([0x80], output, eob, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => CcittFax.DecodePdf([0, 0, 0], output, eol, cancellationToken)).Throws<InvalidDataException>();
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

    /// <summary>Exercises each combination of scan-line and stream-end options on generated images.</summary>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    [Test]
    public void DecodePdf_GeneratedFraming_PreservesEveryVisibleSample(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 177;
        const int MaximumRows = 14;
        const int MaximumK = 5;
        const int Cases = 260;
        var size = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumRows], static (width, height) => new ImageSize(width, height));
        var framing = Gen.Select(
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            static (eol, align, eob, black) => new Framing(eol, align, eob, black));
        Gen.Select(size, Gen.Int[-1, MaximumK], framing, Gen.Int, static (raster, k, flags, seed) => new Sample(raster, k, flags, seed))
            .Sample(sample => RoundTrip(sample, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Compares visible bits and checks deterministic output padding.</summary>
    /// <param name="sample">The generated image and framing.</param>
    /// <param name="cancellationToken">Cancels coding and decoding.</param>
    /// <returns>Whether the full raster was recovered.</returns>
    private static bool RoundTrip(Sample sample, CancellationToken cancellationToken)
    {
        var (size, k, flags, seed) = sample;
        var options = new CcittPdfFaxOptions(size, k, flags.EndOfLine, flags.Align, flags.EndOfBlock, flags.BlackIsOne);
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
    /// <param name="K">The PDF coding scheme.</param>
    /// <param name="Flags">The framing controls.</param>
    /// <param name="Seed">The sample generator seed.</param>
    private readonly record struct Sample(ImageSize Size, int K, Framing Flags, int Seed);
}
