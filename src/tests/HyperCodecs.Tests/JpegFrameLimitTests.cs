// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks frame descriptors, size limits and the DNL marker.</summary>
public sealed class JpegFrameLimitTests
{
    /// <summary>The width and height of the smallest image.</summary>
    private const int Block = 8;

    /// <summary>The largest frame dimension a JPEG can declare.</summary>
    private const int MaximumDimension = 65_535;

    /// <summary>The marker byte of a DNL segment.</summary>
    private const byte DefineLinesMarker = 0xDC;

    /// <summary>The scan data of one empty block.</summary>
    private const string EmptyBlock = "00";

    /// <summary>Gets the frame header of a markerless image that declares no height.</summary>
    private static ReadOnlySpan<byte> ZeroHeightFrame => [0x08, 0x00, 0x00, 0x00, 0x08, 0x01, 0x01, 0x11, 0x00];

    /// <summary>Rejects a markerless frame that declares no height.</summary>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    public async Task ReadMarkerless_ZeroHeight_ThrowsInvalidData() =>
        await Assert.That(static () => JpegHeader.ReadMarkerless(ZeroHeightFrame, 0)).Throws<InvalidDataException>();

    /// <summary>Rejects a frame with two components because it has no RGBA meaning.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    public async Task Decode_TwoComponents_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Frame(
                JpegMarker.StartOfFrame0,
                JpegTestStream.BytePrecision,
                Block,
                Block,
                JpegTestStream.Component(JpegTestStream.FirstComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable),
                JpegTestStream.Component(JpegTestStream.SecondComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable)),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            JpegTestStream.Entropy(EmptyBlock),
            JpegTestStream.End());
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects two components that share an identifier.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    public async Task Decode_DuplicateComponent_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Frame(
                JpegMarker.StartOfFrame0,
                JpegTestStream.BytePrecision,
                Block,
                Block,
                JpegTestStream.Component(JpegTestStream.FirstComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable),
                JpegTestStream.Component(JpegTestStream.SecondComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable),
                JpegTestStream.Component(JpegTestStream.FirstComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable)),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            JpegTestStream.Entropy(EmptyBlock),
            JpegTestStream.End());
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a frame whose coefficient blocks cannot fit in one array.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    public async Task Decode_OversizedCoefficientPlane_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = HugeFrame(JpegMarker.StartOfFrame0);
        var header = JpegHeader.Read(source, sizeOnly: false, cancellationToken);
        await Assert.That(() => JpegDiscreteCosineTransform.Decode(source, [], header, [], false, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a lossless frame whose sample planes cannot fit in one array.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    public async Task Decode_OversizedLosslessPlane_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = HugeFrame(JpegMarker.StartOfFrame3);
        var header = JpegHeader.Read(source, sizeOnly: false, cancellationToken);
        await Assert.That(() => JpegLossless.Decode(source, [], header, [], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a DNL segment that has no height.</summary>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>A task that completes after the segment is rejected.</returns>
    [Test]
    public async Task Read_EmptyDefineLines_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = ZeroHeightStream(
            JpegTestStream.Entropy(EmptyBlock),
            JpegTestStream.Segment((JpegMarker)DefineLinesMarker),
            JpegTestStream.End());
        await Assert.That(() => JpegHeader.Read(source, sizeOnly: true, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a zero-height frame whose first scan is not followed by any marker.</summary>
    /// <param name="entropy">The bytes after the scan header.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    [Arguments(new byte[] { 0x3F })]
    [Arguments(new byte[] { 0xFF, 0xFF })]
    public async Task Read_NoMarkerAfterFirstScan_ThrowsInvalidData(byte[] entropy, CancellationToken cancellationToken)
    {
        var source = ZeroHeightStream(entropy);
        await Assert.That(() => JpegHeader.Read(source, sizeOnly: true, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a DNL segment that follows a later scan instead of the first.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    public async Task Decode_DefineLinesAfterLaterScan_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[] lines = [0x00, (byte)Block];
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.ColorFrame(JpegMarker.StartOfFrame0, Block, Block, JpegTestStream.NoSampling),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            JpegTestStream.Entropy(EmptyBlock),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.SecondComponent, 0)),
            JpegTestStream.Entropy(EmptyBlock),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.ThirdComponent, 0)),
            JpegTestStream.Entropy(EmptyBlock),
            JpegTestStream.Segment((JpegMarker)DefineLinesMarker, lines),
            JpegTestStream.End());
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a baseline gray stream that leaves the height to a later DNL segment.</summary>
    /// <param name="parts">The bytes that follow the scan header.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] ZeroHeightStream(params byte[][] parts) => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
        JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, Block, 0),
        JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
        JpegTestStream.Join(parts));

    /// <summary>Builds a stream that declares the largest frame.</summary>
    /// <param name="process">The frame process.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] HugeFrame(JpegMarker process) => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.GrayFrame(process, MaximumDimension, MaximumDimension),
        JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
        JpegTestStream.Entropy(EmptyBlock));
}
