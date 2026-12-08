// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks coefficient range errors, cut detail magnitudes, markerless scans and sink callbacks.</summary>
public sealed class JpegCoefficientErrorTests
{
    /// <summary>The width and height of one block.</summary>
    private const int Block = 8;

    /// <summary>The average symbol with a fifteen bit magnitude.</summary>
    private const byte LargeCategory = 15;

    /// <summary>The magnitude bits of the largest positive fifteen bit difference.</summary>
    private const string LargeMagnitude = "111111111111111";

    /// <summary>The detail symbol with a four bit magnitude.</summary>
    private const byte FourBits = 0x04;

    /// <summary>The detail symbol for an end-of-band run across blocks.</summary>
    private const byte EndRun = 0x10;

    /// <summary>The code length of the five-bit detail table.</summary>
    private const int FiveBitCode = 5;

    /// <summary>The detail symbol for a run of one zero before a one-bit value.</summary>
    private const byte RunOfOneBit = 0x11;

    /// <summary>The successive approximation of a first scan that keeps one bit back.</summary>
    private const int FirstApproximation = 0x01;

    /// <summary>The successive approximation of the scan that refines that bit.</summary>
    private const int RefinementApproximation = 0x10;

    /// <summary>Gets the markerless frame header, with its component descriptor last.</summary>
    private static ReadOnlySpan<byte> MarkerlessFrame => [0x08, 0x00, 0x08, 0x00, 0x08, 0x01, 0x01, 0x11, 0x00];

    /// <summary>Gets the scan header payload of one component.</summary>
    private static ReadOnlySpan<byte> MarkerlessScan => [0x01, 0x01, 0x00, 0x00, 0x3F, 0x00];

    /// <summary>Gets the Huffman definitions of the markerless scan, with an eight-bit average code so that the entropy reader buffers no later byte.</summary>
    private static ReadOnlySpan<byte> MarkerlessHuffman =>
    [
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x10, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
    ];

    /// <summary>Rejects an average that leaves the signed sixteen-bit range.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_AverageOutOfRange_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Gray(
            Block + Block,
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, LargeCategory),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Entropy($"0{LargeMagnitude}00{LargeMagnitude}"));
        var destination = new byte[(Block + Block) * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a progressive detail coefficient that leaves the signed sixteen-bit range after its approximation shift.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_ShiftedDetailOutOfRange_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var selector = JpegTestStream.Selector(JpegTestStream.FirstComponent, 0);
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame2, Block, Block),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Scan(0, 0, 0, selector),
            JpegTestStream.Entropy("0"),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, LargeCategory),
            JpegTestStream.Scan(1, (Block * Block) - 1, 1, selector),
            JpegTestStream.Entropy($"0{LargeMagnitude}"),
            JpegTestStream.End());
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("exceeds its range");
    }

    /// <summary>Rejects a refinement run that needs more zero coefficients than the band holds.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_RefinementRunBeyondBand_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var selector = JpegTestStream.Selector(JpegTestStream.FirstComponent, 0);
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame2, Block, Block),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Scan(0, 0, 0, selector),
            JpegTestStream.Entropy("0"),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Scan(1, 1, FirstApproximation, selector),
            JpegTestStream.Entropy("0"),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, RunOfOneBit),
            JpegTestStream.Scan(1, 1, RefinementApproximation, selector),
            JpegTestStream.Entropy("01"),
            JpegTestStream.End());
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("refinement run");
    }

    /// <summary>Rejects an end-of-band run across blocks in a sequential frame.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_SequentialEndRun_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Gray(
            Block,
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, EndRun),
            JpegTestStream.Entropy("00"));
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Recovers when a detail magnitude is cut after its symbol.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is recovered.</returns>
    [Test]
    public async Task Decode_CutDetailMagnitude_Recovers(CancellationToken cancellationToken)
    {
        var complete = Gray(
            Block,
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, FiveBitCode, FourBits),
            JpegTestStream.Entropy("000000"));
        var source = complete[..^JpegTestStream.End().Length];
        var header = JpegHeader.Read(source, sizeOnly: false, cancellationToken);
        var output = new byte[Block * Block];
        JpegDiscreteCosineTransform.Decode(source, output, header, [], true, cancellationToken);
        await Assert.That(output).IsNotEmpty();
    }

    /// <summary>Rejects entropy bytes left over after a markerless scan.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the scan is rejected.</returns>
    [Test]
    public async Task DecodeVideo_ExtraMarkerlessBytes_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var frame = MarkerlessFrame.ToArray();
        var header = JpegHeader.ReadMarkerless(frame, 0);
        var quantisation = JpegTestStream.Join([JpegTestStream.FirstTable], new byte[JpegDiscreteCosineTransformOrder.Coefficients]);
        quantisation.AsSpan(1).Fill(JpegTestStream.FlatStep);
        var entropy = JpegTestStream.Entropy("000000000");
        await Assert.That(() => DecodeMarkerless(frame, header, quantisation, [.. entropy, 0], cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("Extra data");
    }

    /// <summary>Loads a tables-only stream that holds each marker a tables stream may carry.</summary>
    /// <param name="marker">The marker of the table segment.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the scan is decoded.</returns>
    [Test]
    [Arguments(0xC4)]
    [Arguments(0xDB)]
    [Arguments(0xCC)]
    [Arguments(0xDD)]
    [Arguments(0xFE)]
    [Arguments(0xE0)]
    [Arguments(0xEF)]
    public async Task DecodeVideo_TableMarkerInInitialTables_Decodes(int marker, CancellationToken cancellationToken)
    {
        var payload = marker switch
        {
            0xC4 => MarkerlessHuffman.ToArray(),
            0xDB => [.. new byte[1], .. Enumerable.Repeat(JpegTestStream.FlatStep, JpegDiscreteCosineTransformOrder.Coefficients)],
            _ => new byte[] { 0x00, 0x01 },
        };
        var tables = JpegTestStream.Join(JpegTestStream.Start(), JpegTestStream.Segment((JpegMarker)marker, payload), JpegTestStream.End());

        // The scan decodes, then the missing video frame is the only failure, which shows that the tables stream was accepted.
        await Assert.That(() => DecodeInitialTables(tables, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects each marker that cannot appear in a tables-only stream.</summary>
    /// <param name="marker">The marker of the segment.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(0xC0)]
    [Arguments(0xDA)]
    [Arguments(0xDF)]
    [Arguments(0xF0)]
    public async Task DecodeVideo_FrameMarkerInInitialTables_ThrowsInvalidData(int marker, CancellationToken cancellationToken)
    {
        var tables = JpegTestStream.Join(JpegTestStream.Start(), JpegTestStream.Segment((JpegMarker)marker, 0x00, 0x01), JpegTestStream.End());
        await Assert.That(() => DecodeInitialTables(tables, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Calls the callbacks that carry no work for a histogram pass.</summary>
    /// <returns>A task that completes after the callbacks run.</returns>
    [Test]
    public async Task FrequencySink_IgnoredCallbacks_LeaveHistogramUnchanged()
    {
        var frequencies = new uint[1];
        CallIgnored(frequencies);
        await Assert.That(frequencies[0]).IsEqualTo(0U);
    }

    /// <summary>Calls the restart callback of the coefficient copy pass.</summary>
    /// <returns>A task that completes after the callback runs.</returns>
    [Test]
    public async Task BufferSink_Restart_DoesNothing() =>
        await Assert.That(static () => RestartBufferSink()).ThrowsNothing();

    /// <summary>Calls every ignored callback on a histogram sink.</summary>
    /// <param name="frequencies">The histogram storage.</param>
    private static void CallIgnored(uint[] frequencies)
    {
        var sink = new JpegHuffmanFrequencySink(frequencies);
        IgnoreBits(ref sink);
        CallRestart(ref sink);
    }

    /// <summary>Restarts a coefficient copy sink.</summary>
    private static void RestartBufferSink()
    {
        var sink = new JpegProgressiveBufferSink(default);
        CallRestart(ref sink);
    }

    /// <summary>Writes an empty raw bit run.</summary>
    /// <typeparam name="T">The sink type.</typeparam>
    /// <param name="sink">The sink.</param>
    private static void IgnoreBits<T>(ref T sink)
        where T : IJpegHuffmanSink, allows ref struct => sink.WriteBits(0, 0);

    /// <summary>Starts a restart interval on any sink.</summary>
    /// <typeparam name="T">The sink type.</typeparam>
    /// <param name="sink">The sink.</param>
    private static void CallRestart<T>(ref T sink)
        where T : IJpegRestartSink, allows ref struct => sink.Restart(0);

    /// <summary>Builds a sequential gray stream with custom tables.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="average">The average table.</param>
    /// <param name="detail">The detail table.</param>
    /// <param name="entropy">The scan data.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] Gray(int width, byte[] average, byte[] detail, byte[] entropy) => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
        JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, width, Block),
        average,
        detail,
        JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
        entropy,
        JpegTestStream.End());

    /// <summary>Decodes the markerless test scan after loading a tables-only stream.</summary>
    /// <param name="tables">The tables-only stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeInitialTables(byte[] tables, CancellationToken cancellationToken)
    {
        var frame = MarkerlessFrame.ToArray();
        var header = JpegHeader.ReadMarkerless(frame, 0);
        var quantisation = JpegTestStream.Join([JpegTestStream.FirstTable], new byte[JpegDiscreteCosineTransformOrder.Coefficients]);
        quantisation.AsSpan(1).Fill(JpegTestStream.FlatStep);
        DecodeMarkerless(frame, header, quantisation, JpegTestStream.Entropy("000000000"), cancellationToken, tables);
    }

    /// <summary>Decodes a markerless scan from its pieces.</summary>
    /// <param name="frame">The frame header payload.</param>
    /// <param name="header">The parsed frame.</param>
    /// <param name="quantisation">The quantisation payload.</param>
    /// <param name="entropy">The unstuffed entropy bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <param name="initialTables">An optional tables-only stream loaded before the scan.</param>
    private static void DecodeMarkerless(byte[] frame, in JpegHeader header, byte[] quantisation, byte[] entropy, CancellationToken cancellationToken, byte[]? initialTables = null)
    {
        var scan = new JpegMarkerlessScan(quantisation, MarkerlessHuffman, MarkerlessScan, entropy);
        var input = new JpegDiscreteCosineTransformInput(frame, initialTables ?? [], false, scan);
        JpegDiscreteCosineTransform.DecodeVideo(input, new(null, 0, 1), header, cancellationToken);
    }
}
