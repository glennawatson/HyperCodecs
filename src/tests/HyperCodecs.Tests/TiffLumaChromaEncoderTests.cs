// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks emitted Section 21 metadata, sampling units and non-JPEG strip codecs.</summary>
public sealed class TiffLumaChromaEncoderTests
{
    /// <summary>Checks full-range primary colors in a SIMD group and its one-pixel tail.</summary>
    /// <param name="cancellationToken">Cancels encoding or directory reads.</param>
    /// <returns>The exact metadata and sample assertions.</returns>
    [Test]
    public async Task EncodeLumaChroma_FullChroma_WritesExactCodesAndReferenceValues(CancellationToken cancellationToken)
    {
        const int Width = 5;
        var pixels = Convert.FromHexString("FF0000000000FF7700FF00CCFFFFFF01000000FF");
        var encoded = Encode(pixels, new(Width, 1), TiffChromaSubsampling.Full, TiffEncodingCompression.Default, cancellationToken);
        var directory = TiffDirectoryReader.ReadPage(encoded.WrittenSpan, 0, cancellationToken);
        var fields = new TiffPageFields(encoded.WrittenSpan, directory, cancellationToken);
        var samples = ReadStrip(fields, encoded.WrittenMemory, 0);
        const string References = "0000000001000000FF000000010000008000000001000000FF000000010000008000000001000000FF00000001000000";
        const string Expected = "4C55FF1DFF6B962C15FF8080008080";
        var references = Convert.ToHexString(fields.RawValues(TiffTag.ReferenceBlackWhite, TiffFieldType.Rational));
        await Assert.That(references).IsEqualTo(References);
        await Assert.That(Convert.ToHexString(samples.Span)).IsEqualTo(Expected);
    }

    /// <summary>Checks luma ordering and centered averaging against a two-by-two unit with balanced chroma.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The exact sampling-unit check.</returns>
    [Test]
    public async Task EncodeLumaChroma_CenteredTwoByTwo_StoresLumaThenAveragedChroma(CancellationToken cancellationToken)
    {
        const int Side = 2;
        var pixels = Convert.FromHexString("FF0000000000FF0000FF0000FFFFFF00");
        var encoded = Encode(pixels, new(Side, Side), TiffChromaSubsampling.HalfBoth, TiffEncodingCompression.Uncompressed, cancellationToken);
        var directory = TiffDirectoryReader.ReadPage(encoded.WrittenSpan, 0, cancellationToken);
        var fields = new TiffPageFields(encoded.WrittenSpan, directory, cancellationToken);
        var sample = Convert.ToHexString(ReadStrip(fields, encoded.WrittenMemory, 0).Span);
        await Assert.That(sample).IsEqualTo("4C1D96FF8080");
    }

    /// <summary>Checks aligned strip offsets for each supported luma-chroma compression.</summary>
    /// <param name="compression">The compression tag.</param>
    /// <param name="width">The width, including rows wider than the usual strip target.</param>
    /// <param name="height">The height, including a final short strip.</param>
    /// <param name="cancellationToken">Cancels writing or decoding.</param>
    /// <returns>The strip and pixel checks.</returns>
    [Test]
    [Arguments(TiffEncodingCompression.Uncompressed, 2731, 3)]
    [Arguments(TiffEncodingCompression.Lzw, 513, 45)]
    [Arguments(TiffEncodingCompression.Lzw, 11_003, 2)]
    [Arguments(TiffEncodingCompression.Lzw, 3_072, 65)]
    [Arguments(TiffEncodingCompression.Deflate, 513, 45)]
    [Arguments(TiffEncodingCompression.Zstandard, 513, 45)]
    public async Task EncodeLumaChroma_MultiStrip_WritesAlignedSegments(TiffEncodingCompression compression, int width, int height, CancellationToken cancellationToken)
    {
        const int Seed = 71;
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(pixels);
        var encoded = Encode(pixels, size, TiffChromaSubsampling.Full, compression, cancellationToken);
        var expected = Encode(pixels, size, TiffChromaSubsampling.Full, TiffEncodingCompression.Uncompressed, cancellationToken);
        var wanted = new byte[pixels.Length];
        var actual = new byte[pixels.Length];
        _ = ImageDecoders.Decode(expected.WrittenMemory, wanted, cancellationToken);
        await Assert.That(CountAlignedStrips(encoded.WrittenSpan, cancellationToken)).IsGreaterThan(1);
        _ = ImageDecoders.Decode(encoded.WrittenMemory, actual, cancellationToken);
        await Assert.That(actual.AsSpan().SequenceEqual(wanted)).IsTrue();
        actual.AsSpan().Clear();
        await using var stream = new MemoryStream(encoded.WrittenSpan.ToArray(), writable: false);
        await Assert.That(await TiffStreams.DecodeAsync(stream, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(actual.AsSpan().SequenceEqual(wanted)).IsTrue();
    }

    /// <summary>Rejects dimensions that split a subsampled unit and unsupported compression without writing.</summary>
    /// <param name="width">The visible width.</param>
    /// <param name="height">The visible height.</param>
    /// <param name="subsampling">The requested unit shape.</param>
    /// <param name="compression">The requested compression mode.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The validation and untouched-output assertions.</returns>
    [Test]
    [Arguments(3, 2, TiffChromaSubsampling.HalfBoth, TiffEncodingCompression.Uncompressed)]
    [Arguments(2, 3, TiffChromaSubsampling.HalfBoth, TiffEncodingCompression.Uncompressed)]
    [Arguments(2, 2, TiffChromaSubsampling.HalfBoth, TiffEncodingCompression.PackBits)]
    [Arguments(2, 2, (TiffChromaSubsampling)255, TiffEncodingCompression.Uncompressed)]
    [Arguments(2, 2, TiffChromaSubsampling.HalfBoth, (TiffEncodingCompression)2)]
    [Arguments(2, 2, TiffChromaSubsampling.HalfBoth, (TiffEncodingCompression)6)]
    [Arguments(2, 2, TiffChromaSubsampling.HalfBoth, (TiffEncodingCompression)9)]
    [Arguments(2, 2, TiffChromaSubsampling.HalfBoth, (TiffEncodingCompression)99)]
    [Arguments(2, 2, TiffChromaSubsampling.HalfBoth, (TiffEncodingCompression)50_001)]
    [Arguments(2, 2, TiffChromaSubsampling.HalfBoth, (TiffEncodingCompression)(-1))]
    public async Task EncodeLumaChroma_InvalidOptions_LeavesWriterUntouched(
        int width,
        int height,
        TiffChromaSubsampling subsampling,
        TiffEncodingCompression compression,
        CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => TiffImages.EncodeLumaChroma(pixels, size, output, subsampling, compression, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks generated colors and aligned extents against independent floating-point coefficients.</summary>
    /// <param name="subsampling">The chosen TIFF sampling-unit shape.</param>
    /// <param name="horizontal">The unit width.</param>
    /// <param name="vertical">The unit height.</param>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    /// <returns>The generated sample comparison.</returns>
    [Test]
    [Arguments(TiffChromaSubsampling.Full, 1, 1)]
    [Arguments(TiffChromaSubsampling.HalfHorizontal, 2, 1)]
    [Arguments(TiffChromaSubsampling.HalfBoth, 2, 2)]
    [Arguments(TiffChromaSubsampling.QuarterHorizontal, 4, 1)]
    [Arguments(TiffChromaSubsampling.QuarterHorizontalHalfVertical, 4, 2)]
    [Arguments(TiffChromaSubsampling.QuarterBoth, 4, 4)]
    public async Task EncodeLumaChroma_GeneratedUnits_MatchReferenceMatrix(
        TiffChromaSubsampling subsampling,
        int horizontal,
        int vertical,
        CancellationToken cancellationToken)
    {
        const int Bound = 17;
        const int Cases = 50;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, Bound], Gen.Int[1, Bound], (width, height) => new ImageSize(width * horizontal, height * vertical));
        var inputs = Gen.Select(sizes, Gen.Int, static (size, seed) => new Sample(size, seed));
        var sampling = new ImageSize(horizontal, vertical);
        await Assert.That(() => inputs.Sample(
            sample => VerifyUnits(sample, subsampling, sampling, cancellationToken),
            seed: Seed,
            iter: Cases,
            threads: 1)).ThrowsNothing();
    }

    /// <summary>Writes one case to a forward-only array writer.</summary>
    /// <param name="pixels">The top-down red-green-blue-alpha data.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="subsampling">The chroma geometry.</param>
    /// <param name="compression">The requested strip encoding.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The completed TIFF bytes.</returns>
    private static ArrayBufferWriter<byte> Encode(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        TiffChromaSubsampling subsampling,
        TiffEncodingCompression compression,
        CancellationToken cancellationToken)
    {
        var encoded = new ArrayBufferWriter<byte>();
        TiffImages.EncodeLumaChroma(pixels, size, encoded, subsampling, compression, cancellationToken);
        return encoded;
    }

    /// <summary>Checks one generated TIFF against its independently calculated sample units.</summary>
    /// <param name="sample">The dimensions and noise seed.</param>
    /// <param name="subsampling">The encoder's sampling selection.</param>
    /// <param name="sampling">The reference unit dimensions.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>Whether the stored units agree with the reference.</returns>
    private static bool VerifyUnits(Sample sample, TiffChromaSubsampling subsampling, ImageSize sampling, CancellationToken cancellationToken)
    {
        var pixels = new byte[sample.Size.RedGreenBlueAlphaByteCount];
        new SeededRandom(sample.Seed).NextBytes(pixels);
        var encoded = Encode(pixels, sample.Size, subsampling, TiffEncodingCompression.Uncompressed, cancellationToken);
        var directory = TiffDirectoryReader.ReadPage(encoded.WrittenSpan, 0, cancellationToken);
        var fields = new TiffPageFields(encoded.WrittenSpan, directory, cancellationToken);
        var actual = ReadStrip(fields, encoded.WrittenMemory, 0).Span;
        return TiffLumaChromaReference.Match(pixels, sample.Size, sampling, actual);
    }

    /// <summary>Checks all stored segment positions and lengths against the complete file.</summary>
    /// <param name="file">The encoded TIFF.</param>
    /// <param name="cancellationToken">Cancels directory validation.</param>
    /// <returns>The number of aligned, nonoverlapping strips or zero for invalid offsets.</returns>
    private static int CountAlignedStrips(ReadOnlySpan<byte> file, CancellationToken cancellationToken)
    {
        var directory = TiffDirectoryReader.ReadPage(file, 0, cancellationToken);
        var fields = new TiffPageFields(file, directory, cancellationToken);
        var offsets = fields.Integers(TiffTag.StripOffsets);
        var lengths = fields.Integers(TiffTag.StripByteCounts);
        var prior = 0UL;
        for (var index = 0; index < offsets.Count; index++)
        {
            var offset = offsets.Get(index);
            var length = lengths.Get(index);
            if ((offset & 1) != 0 || offset < prior || offset + length > (ulong)file.Length)
            {
                return 0;
            }

            prior = offset + length;
        }

        return offsets.Count;
    }

    /// <summary>Reads the strip bytes identified by its directory fields.</summary>
    /// <param name="fields">The classic TIFF directory.</param>
    /// <param name="file">The encoded file.</param>
    /// <param name="index">The strip's index.</param>
    /// <returns>The stored segment payload.</returns>
    private static ReadOnlyMemory<byte> ReadStrip(TiffPageFields fields, ReadOnlyMemory<byte> file, int index) =>
        file.Slice((int)fields.Integers(TiffTag.StripOffsets).Get(index), (int)fields.Integers(TiffTag.StripByteCounts).Get(index));

    /// <summary>A generated raster and noise seed.</summary>
    /// <param name="Size">The aligned dimensions.</param>
    /// <param name="Seed">The deterministic pixel generator seed.</param>
    private readonly record struct Sample(ImageSize Size, int Seed);
}
