// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks that each kind of malformed JPEG header, table and scan is rejected with a specific error.</summary>
public sealed class JpegMalformedStreamTests
{
    /// <summary>The side of the test image.</summary>
    private const int Side = 8;

    /// <summary>The marker of a baseline frame.</summary>
    private const int Baseline = 0xC0;

    /// <summary>The marker of a progressive frame.</summary>
    private const int Progressive = 0xC2;

    /// <summary>The marker of a lossless frame.</summary>
    private const int LosslessFrame = 0xC3;

    /// <summary>The marker of an extended frame.</summary>
    private const int Extended = 0xC1;

    /// <summary>The coded bits of one symbol of the shortest code.</summary>
    private const string OneSymbol = "00";

    /// <summary>The number of code length counts in a table.</summary>
    private const int CountBytes = 16;

    /// <summary>The sampling byte of a component sampled at half the width.</summary>
    private const byte HalfWidth = 0x21;

    /// <summary>The number of ushort samples of the raw output.</summary>
    private const int RawSamples = Side * Side * 2;

    /// <summary>Rejects scan headers whose shape is invalid for the process.</summary>
    /// <param name="process">The frame marker.</param>
    /// <param name="payload">The scan header payload, as hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(Baseline, "00003F00")]
    [Arguments(Baseline, "0201000200003F00")]
    [Arguments(Baseline, "010100003F")]
    [Arguments(Baseline, "010100")]
    [Arguments(Progressive, "010100050300")]
    [Arguments(Progressive, "010100014000")]
    [Arguments(Progressive, "010100013F0E")]
    [Arguments(Progressive, "010100013F30")]
    [Arguments(Progressive, "010100000500")]
    public async Task Decode_MalformedScanHeader_ThrowsInvalidData(int process, string payload, CancellationToken cancellationToken)
    {
        var source = Gray((JpegMarker)process, JpegTestStream.Segment(JpegMarker.StartOfScan, Convert.FromHexString(payload)), JpegTestStream.Entropy(OneSymbol));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a scan that selects a component the frame does not have.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_UnknownScanComponent_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var scan = JpegTestStream.SequentialScan(JpegTestStream.Selector(Side + 1, JpegTestStream.FirstTable));
        var source = Gray(JpegMarker.StartOfFrame0, scan, JpegTestStream.Entropy(OneSymbol));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("scan component");
    }

    /// <summary>Rejects an average category that has no valid magnitude.</summary>
    /// <param name="category">The symbol of the average table.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(17)]
    public async Task Decode_AverageCategoryTooLarge_ThrowsInvalidData(int category, CancellationToken cancellationToken)
    {
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, Side, Side),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, (byte)category),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, JpegTestStream.FirstTable)),
            JpegTestStream.Entropy(OneSymbol),
            JpegTestStream.End());
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("category");
    }

    /// <summary>Rejects Huffman tables with an invalid selector, length or symbol count.</summary>
    /// <param name="payload">The table definition payload, as hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments("0001")]
    [Arguments("20" + "01000000000000000000000000000000" + "00")]
    [Arguments("04" + "01000000000000000000000000000000" + "00")]
    [Arguments("00" + "00000000000000000000000000000000")]
    [Arguments("00" + "FFFF0000000000000000000000000000")]
    [Arguments("00" + "02000000000000000000000000000000" + "00")]
    public async Task Decode_MalformedHuffmanTable_ThrowsInvalidData(string payload, CancellationToken cancellationToken)
    {
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, Side, Side),
            JpegTestStream.Segment(JpegMarker.DefineHuffmanTable, Convert.FromHexString(payload)),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, JpegTestStream.FirstTable)),
            JpegTestStream.Entropy(OneSymbol),
            JpegTestStream.End());
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects frames with a zero width, a wrong descriptor count or an invalid sampling factor.</summary>
    /// <param name="payload">The frame header payload, as hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments("080008000001011100")]
    [Arguments("080008000802011100")]
    [Arguments("080008000801010000")]
    [Arguments("080008000801015000")]
    [Arguments("080008000801011000")]
    [Arguments("080008000801011500")]
    public async Task Decode_MalformedFrameHeader_ThrowsInvalidData(string payload, CancellationToken cancellationToken)
    {
        var frame = JpegTestStream.Segment(JpegMarker.StartOfFrame0, Convert.FromHexString(payload));
        var source = JpegTestStream.Join(JpegTestStream.Start(), JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep), frame, JpegTestStream.End());
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects lossless scan headers with an invalid shape, predictor or point transform.</summary>
    /// <param name="payload">The scan header payload, as hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments("0201000200" + "010000")]
    [Arguments("01010001" + "00")]
    [Arguments("010100000000")]
    [Arguments("010100080000")]
    [Arguments("010100010100")]
    [Arguments("010100010008")]
    [Arguments("0101400100" + "00")]
    [Arguments("0101010100" + "0000")]
    [Arguments("010130010000")]
    public async Task Decode_MalformedLosslessScan_ThrowsInvalidData(string payload, CancellationToken cancellationToken)
    {
        var source = Lossless(Convert.FromHexString(payload), JpegTestStream.Entropy(OneSymbol));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a lossless scan that lists the same component twice.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_LosslessRepeatedComponent_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Frame(
                JpegMarker.StartOfFrame3,
                JpegTestStream.BytePrecision,
                Side,
                Side,
                JpegTestStream.Component(JpegTestStream.FirstComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable),
                JpegTestStream.Component(JpegTestStream.SecondComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable)),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Scan(
                1,
                0,
                0,
                JpegTestStream.Selector(JpegTestStream.FirstComponent, JpegTestStream.FirstTable),
                JpegTestStream.Selector(JpegTestStream.FirstComponent, JpegTestStream.FirstTable)),
            JpegTestStream.Entropy(OneSymbol),
            JpegTestStream.End());
        await Assert.That(() => JpegLossless.DecodeRaw(source, new ushort[RawSamples], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a lossless difference category beyond the largest.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_LosslessCategoryTooLarge_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const byte category = 17;
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame3, Side, Side),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, category),
            JpegTestStream.Scan(1, 0, 0, JpegTestStream.Selector(JpegTestStream.FirstComponent, JpegTestStream.FirstTable)),
            JpegTestStream.Entropy(OneSymbol),
            JpegTestStream.End());
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("category");
    }

    /// <summary>Does not expand subsampled lossless components to raw samples.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task DecodeRaw_SubsampledComponents_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Frame(
                JpegMarker.StartOfFrame3,
                JpegTestStream.BytePrecision,
                Side,
                Side,
                JpegTestStream.Component(JpegTestStream.FirstComponent, HalfWidth, JpegTestStream.FirstTable),
                JpegTestStream.Component(JpegTestStream.SecondComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable)),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Scan(1, 0, 0, JpegTestStream.Selector(JpegTestStream.FirstComponent, JpegTestStream.FirstTable)),
            JpegTestStream.Entropy(OneSymbol),
            JpegTestStream.End());
        await Assert.That(() => JpegLossless.DecodeRaw(source, new ushort[RawSamples], cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects, for a PDF image, a lossless frame or a twelve-bit frame in strict mode.</summary>
    /// <param name="process">The frame marker.</param>
    /// <param name="precision">The sample precision.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(LosslessFrame, JpegTestStream.BytePrecision)]
    [Arguments(Extended, JpegTestStream.ExtendedPrecision)]
    public async Task GetInformation_UnsupportedFrameInStrictMode_ThrowsNotSupported(int process, int precision, CancellationToken cancellationToken)
    {
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.Frame((JpegMarker)process, precision, Side, Side, JpegTestStream.Component(JpegTestStream.FirstComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable)),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, JpegTestStream.FirstTable)),
            JpegTestStream.Entropy(OneSymbol),
            JpegTestStream.End());
        await Assert.That(() => JpegPdfImages.GetInformation(source, JpegPdfReadMode.Strict, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Builds a gray stream with a chosen frame process and scan.</summary>
    /// <param name="process">The frame process.</param>
    /// <param name="scan">The scan header segment.</param>
    /// <param name="entropy">The entropy bytes.</param>
    /// <returns>The stream.</returns>
    private static byte[] Gray(JpegMarker process, byte[] scan, byte[] entropy) => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
        JpegTestStream.GrayFrame(process, Side, Side),
        JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
        scan,
        entropy,
        JpegTestStream.End());

    /// <summary>Builds a one-component lossless stream with a raw scan header.</summary>
    /// <param name="payload">The scan header payload.</param>
    /// <param name="entropy">The entropy bytes.</param>
    /// <returns>The stream.</returns>
    private static byte[] Lossless(byte[] payload, byte[] entropy) => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.GrayFrame(JpegMarker.StartOfFrame3, Side, Side),
        JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Segment(JpegMarker.StartOfScan, payload),
        entropy,
        JpegTestStream.End());

    /// <summary>Decodes a stream to RGBA.</summary>
    /// <param name="source">The stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void Decode(byte[] source, CancellationToken cancellationToken) =>
        ImageDecoders.Decode(source, new byte[Side * Side * ImageSize.PixelBytes], cancellationToken);
}
