// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks that malformed scan headers and frame markers are rejected as invalid data.</summary>
public sealed class JpegScanErrorTests
{
    /// <summary>The width and height of the smallest image.</summary>
    private const int Block = 8;

    /// <summary>The sampling that puts sixteen blocks of one component in each coded unit.</summary>
    private const byte DenseSampling = 0x44;

    /// <summary>The last coefficient used by a progressive scan that mixes average and detail data.</summary>
    private const int MixedEnd = 5;

    /// <summary>A sequential scan end that is not the last coefficient.</summary>
    private const int ShortEnd = 62;

    /// <summary>A table selector beyond the four available tables.</summary>
    private const int InvalidTables = 0x44;

    /// <summary>The detail table number that is never defined.</summary>
    private const int UndefinedTable = 0x03;

    /// <summary>The quantisation table that is never defined.</summary>
    private const int UndefinedQuantisation = 1;

    /// <summary>The progressive approximation of a refinement scan.</summary>
    private const int RefinementApproximation = 0x10;

    /// <summary>The restart marker index that does not follow the start of a scan.</summary>
    private const int OutOfOrderRestart = 3;

    /// <summary>Rejects each malformed stream.</summary>
    /// <param name="scenario">The index of the malformed stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(JpegScanErrorScenario.RepeatedComponent)]
    [Arguments(JpegScanErrorScenario.TooManyBlocks)]
    [Arguments(JpegScanErrorScenario.MissingComponent)]
    [Arguments(JpegScanErrorScenario.InvalidHuffmanSelector)]
    [Arguments(JpegScanErrorScenario.UndefinedHuffmanTable)]
    [Arguments(JpegScanErrorScenario.UndefinedQuantisation)]
    [Arguments(JpegScanErrorScenario.RepeatedProgressiveAverage)]
    [Arguments(JpegScanErrorScenario.SequentialRange)]
    [Arguments(JpegScanErrorScenario.MixedBand)]
    [Arguments(JpegScanErrorScenario.InterleavedDetail)]
    [Arguments(JpegScanErrorScenario.ApproximationOrder)]
    [Arguments(JpegScanErrorScenario.ExtraStart)]
    [Arguments(JpegScanErrorScenario.ExtraRestart)]
    [Arguments(JpegScanErrorScenario.ExtraFrame)]
    public async Task Decode_InvalidScan_ThrowsInvalidData(JpegScanErrorScenario scenario, CancellationToken cancellationToken)
    {
        var source = Build(scenario);
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds the stream for one scenario.</summary>
    /// <param name="scenario">The scenario index.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] Build(JpegScanErrorScenario scenario)
    {
        var first = JpegTestStream.Selector(JpegTestStream.FirstComponent, 0);
        return scenario switch
        {
            JpegScanErrorScenario.RepeatedComponent => ColorScan(first, first),
            JpegScanErrorScenario.TooManyBlocks => ColorDenseScan(),
            JpegScanErrorScenario.MissingComponent => ColorScan(first),
            JpegScanErrorScenario.InvalidHuffmanSelector => ColorScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, InvalidTables)),
            JpegScanErrorScenario.UndefinedHuffmanTable => ColorScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, UndefinedTable)),
            JpegScanErrorScenario.UndefinedQuantisation => UndefinedQuantisationStream(),
            JpegScanErrorScenario.RepeatedProgressiveAverage => ProgressiveRepeat(),
            JpegScanErrorScenario.SequentialRange => Spectral(JpegMarker.StartOfFrame0, 0, ShortEnd, 0),
            JpegScanErrorScenario.MixedBand => Spectral(JpegMarker.StartOfFrame2, 0, MixedEnd, 0),
            JpegScanErrorScenario.InterleavedDetail => Spectral(JpegMarker.StartOfFrame2, 1, MixedEnd, 0, true),
            JpegScanErrorScenario.ApproximationOrder => Spectral(JpegMarker.StartOfFrame2, 1, MixedEnd, RefinementApproximation),
            JpegScanErrorScenario.ExtraStart => WithBetween(JpegTestStream.Start()),
            JpegScanErrorScenario.ExtraRestart => WithBetween(JpegTestStream.Restart(OutOfOrderRestart)),
            _ => WithBetween(JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, Block, Block)),
        };
    }

    /// <summary>Builds a three-component frame with the tables its scans need.</summary>
    /// <param name="sampling">The shared sampling.</param>
    /// <param name="process">The frame process.</param>
    /// <param name="scans">The scans and entropy that follow.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] Color(byte sampling, JpegMarker process, params byte[][] scans) => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
        JpegTestStream.ColorFrame(process, Block, Block, sampling),
        JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Join(scans),
        JpegTestStream.End());

    /// <summary>Builds a sequential frame with one scan.</summary>
    /// <param name="selectors">The scan selectors.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] ColorScan(params byte[][] selectors) =>
        Color(JpegTestStream.NoSampling, JpegMarker.StartOfFrame0, JpegTestStream.SequentialScan(selectors), JpegTestStream.Entropy("00"));

    /// <summary>Builds a frame whose interleaved scan holds too many blocks.</summary>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] ColorDenseScan() => Color(
        DenseSampling,
        JpegMarker.StartOfFrame0,
        JpegTestStream.SequentialScan(
            JpegTestStream.Selector(JpegTestStream.FirstComponent, 0),
            JpegTestStream.Selector(JpegTestStream.SecondComponent, 0),
            JpegTestStream.Selector(JpegTestStream.ThirdComponent, 0)),
        JpegTestStream.Entropy("0000"));

    /// <summary>Builds a frame whose component names an undefined quantisation table.</summary>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] UndefinedQuantisationStream() => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
        JpegTestStream.Frame(
            JpegMarker.StartOfFrame0,
            JpegTestStream.BytePrecision,
            Block,
            Block,
            JpegTestStream.Component(JpegTestStream.FirstComponent, JpegTestStream.NoSampling, UndefinedQuantisation)),
        JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
        JpegTestStream.Entropy("00"),
        JpegTestStream.End());

    /// <summary>Builds a progressive frame whose average scan is sent twice.</summary>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] ProgressiveRepeat()
    {
        var scan = JpegTestStream.Scan(0, 0, 0, JpegTestStream.Selector(JpegTestStream.FirstComponent, 0));
        return JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame2, Block, Block),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            scan,
            JpegTestStream.Entropy("0"),
            scan,
            JpegTestStream.Entropy("0"),
            JpegTestStream.End());
    }

    /// <summary>Builds a frame with a scan whose spectral selection is invalid.</summary>
    /// <param name="process">The frame process.</param>
    /// <param name="start">The first coefficient.</param>
    /// <param name="end">The last coefficient.</param>
    /// <param name="approximation">The packed approximation.</param>
    /// <param name="interleaved">Whether the scan covers every component.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] Spectral(JpegMarker process, int start, int end, int approximation, bool interleaved = false)
    {
        var scan = interleaved
            ? JpegTestStream.Scan(
                start,
                end,
                approximation,
                JpegTestStream.Selector(JpegTestStream.FirstComponent, 0),
                JpegTestStream.Selector(JpegTestStream.SecondComponent, 0),
                JpegTestStream.Selector(JpegTestStream.ThirdComponent, 0))
            : JpegTestStream.Scan(start, end, approximation, JpegTestStream.Selector(JpegTestStream.FirstComponent, 0));
        return Color(JpegTestStream.NoSampling, process, scan, JpegTestStream.Entropy("0000"));
    }

    /// <summary>Builds a stream with a marker that cannot occur between scans.</summary>
    /// <param name="marker">The marker bytes to insert.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] WithBetween(byte[] marker) => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
        JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, Block, Block),
        JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
        JpegTestStream.Entropy("00"),
        marker,
        JpegTestStream.End());
}
