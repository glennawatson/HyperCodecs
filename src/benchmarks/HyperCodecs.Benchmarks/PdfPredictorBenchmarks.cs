// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures PDF predictors on multi-row packed gray and RGB samples.</summary>
public class PdfPredictorBenchmarks
{
    /// <summary>The width of each image.</summary>
    private const int Columns = 2048;

    /// <summary>The height of each image.</summary>
    private const int Rows = 32;

    /// <summary>The number of RGB components per pixel.</summary>
    private const int RedGreenBlue = 3;

    /// <summary>The number of grayscale bits per component.</summary>
    private const int GrayDepth = 4;

    /// <summary>The length of one packed grayscale row.</summary>
    private const int GrayStride = Columns * GrayDepth / PdfPredictorLayout.ByteBits;

    /// <summary>The packed grayscale TIFF predictor parameters.</summary>
    private static readonly PdfPredictorOptions _gray = new(PdfImagePredictor.TiffHorizontal, Columns, 1, GrayDepth);

    /// <summary>The 16-bit TIFF predictor parameters.</summary>
    private static readonly PdfPredictorOptions _words = new(PdfImagePredictor.TiffHorizontal, Columns, RedGreenBlue, PdfPredictorLayout.WordBits);

    /// <summary>The adaptive PNG predictor parameters.</summary>
    private static readonly PdfPredictorOptions _png = new(PdfImagePredictor.PngOptimum, Columns, RedGreenBlue, PdfPredictorLayout.ByteBits);

    /// <summary>The packed grayscale layout with an unused low nibble in each row.</summary>
    private static readonly PdfPredictorOptions _oddGray = new(PdfImagePredictor.TiffHorizontal, Columns - 1, 1, GrayDepth);

    /// <summary>The original packed grayscale samples.</summary>
    private readonly byte[] _graySamples = new byte[GrayStride * Rows];

    /// <summary>The original 16-bit RGB samples.</summary>
    private readonly byte[] _wordSamples = new byte[Columns * Rows * RedGreenBlue * sizeof(ushort)];

    /// <summary>The original 8-bit RGB samples.</summary>
    private readonly byte[] _pngSamples = new byte[Columns * Rows * RedGreenBlue];

    /// <summary>The shared caller-owned output or decode buffer.</summary>
    private readonly byte[] _work = new byte[Columns * Rows * RedGreenBlue * sizeof(ushort)];

    /// <summary>The encoded packed grayscale rows.</summary>
    private byte[] _encodedGray = [];

    /// <summary>The encoded 16-bit rows.</summary>
    private byte[] _encodedWords = [];

    /// <summary>The encoded adaptive PNG rows.</summary>
    private byte[] _encodedPng = [];

    /// <summary>The PNG rows using Up at every row.</summary>
    private byte[] _encodedUp = [];

    /// <summary>The PNG stream with an unknown row tag.</summary>
    private byte[] _unknownFilter = [];

    /// <summary>The packed grayscale rows with padding at each end.</summary>
    private byte[] _encodedOddGray = [];

    /// <summary>Builds deterministic packed grayscale and RGB inputs and prepares encoded decode inputs.</summary>
    [GlobalSetup]
    public void Setup()
    {
        Fill(_graySamples, GrayStride);
        Fill(_wordSamples, Columns * RedGreenBlue * sizeof(ushort));
        Fill(_pngSamples, Columns * RedGreenBlue);
        _encodedGray = Prepare(_graySamples, _gray);
        _encodedWords = Prepare(_wordSamples, _words);
        _encodedPng = Prepare(_pngSamples, _png);
        _encodedUp = Prepare(_pngSamples, _png with { Predictor = PdfImagePredictor.PngUp });
        _unknownFilter = _encodedUp.ToArray();
        _unknownFilter[0] = byte.MaxValue;
        _encodedOddGray = Prepare(_graySamples, _oddGray);
    }

    /// <summary>Writes packed TIFF horizontal differences.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodeGray() => PdfPredictorRows.Encode(_graySamples, _work, _gray, CancellationToken.None);

    /// <summary>Restores packed TIFF rows in place.</summary>
    /// <returns>The number of bytes reconstructed.</returns>
    [Benchmark]
    public int DecodeGray() => PdfPredictorRows.Decode(CopyToWork(_encodedGray), _gray, CancellationToken.None);

    /// <summary>Writes wide TIFF horizontal differences.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodeWords() => PdfPredictorRows.Encode(_wordSamples, _work, _words, CancellationToken.None);

    /// <summary>Restores wide TIFF rows in place.</summary>
    /// <returns>The number of bytes reconstructed.</returns>
    [Benchmark]
    public int DecodeWords() => PdfPredictorRows.Decode(CopyToWork(_encodedWords), _words, CancellationToken.None);

    /// <summary>Chooses and applies a PNG filter per row.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodePng() => PdfPredictorRows.Encode(_pngSamples, _work, _png, CancellationToken.None);

    /// <summary>Restores PNG rows and removes their tags in place.</summary>
    /// <returns>The number of bytes reconstructed.</returns>
    [Benchmark]
    public int DecodePng() => PdfPredictorRows.Decode(CopyToWork(_encodedPng), _png, CancellationToken.None);

    /// <summary>Restores PNG Up rows while removing their tags.</summary>
    /// <returns>The number of bytes reconstructed.</returns>
    [Benchmark]
    public int DecodePngUp() => PdfPredictorRows.Decode(CopyToWork(_encodedUp), _png, CancellationToken.None);

    /// <summary>Restores a truncated PNG stream using the previous row and the available final bytes.</summary>
    /// <returns>The number of bytes reconstructed.</returns>
    [Benchmark]
    public int RecoverPng() => PdfPredictorRows.DecodeAvailable(CopyToWork(_encodedPng.AsSpan(0, _encodedPng.Length - 1)), _png, CancellationToken.None);

    /// <summary>Restores a truncated wide TIFF stream that ends with half of a sample.</summary>
    /// <returns>The number of bytes retained.</returns>
    [Benchmark]
    public int RecoverWords() => PdfPredictorRows.DecodeAvailable(CopyToWork(_encodedWords.AsSpan(0, _encodedWords.Length - 1)), _words, CancellationToken.None);

    /// <summary>Treats an unknown PNG tag as an unfiltered row during PDF recovery.</summary>
    /// <returns>The number of bytes reconstructed.</returns>
    [Benchmark]
    public int RecoverUnknownPngFilter() => PdfPredictorRows.DecodeAvailable(CopyToWork(_unknownFilter), _png, PdfPredictorRecovery.TreatUnknownPngFiltersAsNone, CancellationToken.None);

    /// <summary>Reconstructs the packed padding bits when the PDF reader needs them.</summary>
    /// <returns>The number of bytes retained.</returns>
    [Benchmark]
    public int RecoverPackedTiffPadding() => PdfPredictorRows.DecodeAvailable(CopyToWork(_encodedOddGray), _oddGray, PdfPredictorRecovery.IncludePackedTiffPadding, CancellationToken.None);

    /// <summary>Fills an original image with correlated sample rows.</summary>
    /// <param name="target">Receives the generated samples.</param>
    /// <param name="rowBytes">The length of one original row.</param>
    private static void Fill(Span<byte> target, int rowBytes)
    {
        const int ColumnVariation = 17;
        const int RowVariation = 37;
        for (var i = 0; i < target.Length; i++)
        {
            target[i] = unchecked((byte)(((i % rowBytes) / ColumnVariation) + ((i / rowBytes) % RowVariation)));
        }
    }

    /// <summary>Encodes the decode input outside the measured loop.</summary>
    /// <param name="samples">The original sample bytes.</param>
    /// <param name="options">The predictor parameters.</param>
    /// <returns>The predicted bytes.</returns>
    private static byte[] Prepare(byte[] samples, PdfPredictorOptions options)
    {
        var target = new byte[PdfPredictorRows.GetEncodedLength(samples.Length, options)];
        _ = PdfPredictorRows.Encode(samples, target, options, CancellationToken.None);
        return target;
    }

    /// <summary>Copies the input into the reusable in-place buffer.</summary>
    /// <param name="encoded">The predicted bytes.</param>
    /// <returns>The destination slice.</returns>
    private Span<byte> CopyToWork(ReadOnlySpan<byte> encoded)
    {
        var data = _work.AsSpan(0, encoded.Length);
        encoded.CopyTo(data);
        return data;
    }
}
