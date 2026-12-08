// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks frame limits, line counts, PDF transform rules, progressive refinement categories and four-component colour layouts.</summary>
public sealed class JpegEdgeCaseTests
{
    /// <summary>The width and height of one block.</summary>
    private const int Block = 8;

    /// <summary>The height of two stacked blocks.</summary>
    private const int TwoBlocks = 16;

    /// <summary>The quality of encoded four-component images.</summary>
    private const int Quality = 85;

    /// <summary>The refinement symbol whose magnitude category is not valid.</summary>
    private const byte BadCategory = 0x02;

    /// <summary>The first approximation byte of an initial scan that keeps the lowest bit back.</summary>
    private const int InitialApproximation = 0x01;

    /// <summary>The approximation byte of the refinement scan.</summary>
    private const int RefinementApproximation = 0x10;

    /// <summary>The last coefficient of a detail scan.</summary>
    private const int LastCoefficient = 63;

    /// <summary>The number of components in an RGB or luma-chroma frame.</summary>
    private const int ColorComponents = 3;

    /// <summary>The number of components in a CMYK frame.</summary>
    private const int InkComponents = 4;

    /// <summary>The Adobe transform of a CMYK image.</summary>
    private const int NoTransform = 0;

    /// <summary>The Adobe transform of a luma-chroma-black image.</summary>
    private const int LumaChromaBlack = 2;

    /// <summary>The Adobe transform of a luma-chroma image.</summary>
    private const int LumaChromaTransform = 1;

    /// <summary>The Adobe transform of a stream with no Adobe marker.</summary>
    private const int NoMarker = -1;

    /// <summary>The Adobe transform that no component layout uses.</summary>
    private const int UnknownTransform = 5;

    /// <summary>The length that marks the transform byte in an Adobe segment from the segment start.</summary>
    private const int AdobeTransformOffset = 15;

    /// <summary>The colour value that no interpretation uses.</summary>
    private const int UnknownColor = 7;

    /// <summary>The luma sample of the converted pixel.</summary>
    private const byte Luma = 100;

    /// <summary>The chroma sample of the converted pixel.</summary>
    private const byte Chroma = 128;

    /// <summary>The side of the plane set whose byte count is checked.</summary>
    private const int Plane = 10;

    /// <summary>The width of the image whose plane size overflows.</summary>
    private const int HugeSide = 100_000;

    /// <summary>Gets the bytes of the Adobe application marker.</summary>
    private static ReadOnlySpan<byte> AdobeSignature => [0xFF, 0xEE, 0x00, 0x0E, (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e'];

    /// <summary>Rejects dimensions that do not fit one buffer.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="components">The component count.</param>
    /// <returns>A task that completes after the size is rejected.</returns>
    [Test]
    [Arguments(0, 5, 1)]
    [Arguments(5, 0, 1)]
    [Arguments(5, 5, 0)]
    [Arguments(HugeSide, HugeSide, ColorComponents)]
    public async Task ByteCount_UnrepresentableSize_ThrowsInvalidData(int width, int height, int components) =>
        await Assert.That(() => new JpegPdfInformation(new(width, height), components).ByteCount).Throws<InvalidDataException>();

    /// <summary>Counts the bytes of a valid plane set.</summary>
    /// <returns>A task that completes after the count is checked.</returns>
    [Test]
    public async Task ByteCount_ValidSize_MultipliesPlanes() =>
        await Assert.That(new JpegPdfInformation(new(Plane, Plane), ColorComponents).ByteCount).IsEqualTo(Plane * Plane * ColorComponents);

    /// <summary>Rejects precisions and component counts a process cannot code.</summary>
    /// <param name="process">The start-of-frame marker.</param>
    /// <param name="precision">The sample precision.</param>
    /// <param name="components">The component count.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the frame is rejected.</returns>
    [Test]
    [Arguments(0xC0, 12, 1)]
    [Arguments(0xC1, 16, 1)]
    [Arguments(0xC3, 1, 1)]
    [Arguments(0xC3, 17, 1)]
    [Arguments(0xC0, 8, 0)]
    [Arguments(0xC0, 8, 5)]
    public async Task Read_UnsupportedFrame_ThrowsNotSupported(int process, int precision, int components, CancellationToken cancellationToken)
    {
        var source = FrameOnly(process, precision, components);
        await Assert.That(() => JpegHeader.Read(source, sizeOnly: false, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Accepts the extreme precisions that a process allows.</summary>
    /// <param name="process">The start-of-frame marker.</param>
    /// <param name="precision">The sample precision.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task that completes after the header is read.</returns>
    [Test]
    [Arguments(0xC1, 12)]
    [Arguments(0xC3, 2)]
    [Arguments(0xC3, 16)]
    public async Task Read_SupportedPrecision_ReturnsHeader(int process, int precision, CancellationToken cancellationToken)
    {
        var header = JpegHeader.Read(FrameOnly(process, precision, 1), sizeOnly: false, cancellationToken);
        await Assert.That(header.Precision).IsEqualTo(precision);
    }

    /// <summary>Rejects a DNL marker that declares zero lines.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_ZeroLinesInDnl_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = ZeroHeightStream(JpegTestStream.Entropy("00"), JpegTestStream.Segment(JpegMarker.DefineNumberOfLines, 0, 0));
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a zero-height frame whose first scan is followed by a marker other than DNL.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_ZeroLinesWithoutDnl_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = ZeroHeightStream(JpegTestStream.Entropy("00"), JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0));
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("requires DNL");
    }

    /// <summary>Finds the DNL marker after restart markers inside the first scan.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is decoded.</returns>
    [Test]
    public async Task Decode_DnlAfterRestartMarkers_UsesDeclaredLines(CancellationToken cancellationToken)
    {
        var source = ZeroHeightStream(
            JpegTestStream.Join(JpegTestStream.Entropy("00"), JpegTestStream.Restart(0), JpegTestStream.Entropy("00")),
            JpegTestStream.Segment(JpegMarker.DefineNumberOfLines, 0, TwoBlocks),
            JpegTestStream.RestartInterval(1));
        var destination = new byte[Block * TwoBlocks * ImageSize.PixelBytes];
        var size = ImageDecoders.Decode(source, destination, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Block, TwoBlocks));
    }

    /// <summary>Ignores an arithmetic conditioning definition in a Huffman frame.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is decoded.</returns>
    [Test]
    public async Task Decode_ConditioningInHuffmanFrame_IsIgnored(CancellationToken cancellationToken)
    {
        var source = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, Block, Block),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Segment(JpegMarker.DefineArithmeticConditioning, 0x00, 0x01),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            JpegTestStream.Entropy("00"),
            JpegTestStream.End());
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(ImageDecoders.Decode(source, destination, cancellationToken)).IsEqualTo(new(Block, Block));
    }

    /// <summary>Rejects a progressive refinement symbol that declares a magnitude of more than one bit.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_RefinementCategoryAboveOne_ThrowsInvalidData(CancellationToken cancellationToken)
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
            JpegTestStream.Scan(1, LastCoefficient, InitialApproximation, selector),
            JpegTestStream.Entropy("0"),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, BadCategory),
            JpegTestStream.Scan(1, LastCoefficient, RefinementApproximation, selector),
            JpegTestStream.Entropy("0"),
            JpegTestStream.End());
        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("refinement category");
    }

    /// <summary>Decodes four-component images with each Adobe transform and with no Adobe marker.</summary>
    /// <param name="transform">The transform byte to write, or negative one to remove the marker.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after the image is decoded.</returns>
    [Test]
    [Arguments(NoTransform)]
    [Arguments(LumaChromaBlack)]
    [Arguments(NoMarker)]
    public async Task Decode_FourComponents_UsesAdobeTransform(int transform, CancellationToken cancellationToken)
    {
        var inks = new byte[Block * Block * InkComponents];
        for (var index = 0; index < inks.Length; index++)
        {
            inks[index] = (byte)(index * ColorComponents);
        }

        var writer = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeCyanMagentaYellowBlack32(inks, new(Block, Block), Quality, writer, cancellationToken);
        var source = writer.WrittenSpan.ToArray();
        var marker = source.AsSpan().IndexOf(AdobeSignature);
        if (transform == NoMarker)
        {
            source[marker + 1] = (byte)JpegMarker.Comment;
        }
        else
        {
            source[marker + AdobeTransformOffset] = (byte)transform;
        }

        var destination = new byte[Block * Block * ImageSize.PixelBytes];
        await Assert.That(ImageDecoders.Decode(source, destination, cancellationToken)).IsEqualTo(new(Block, Block));
    }

    /// <summary>Applies the PDF colour transform precedence rules to each marker and component layout.</summary>
    /// <param name="components">The component count.</param>
    /// <param name="adobe">The Adobe transform, or negative one when absent.</param>
    /// <param name="color">The colour interpretation as an integer.</param>
    /// <param name="jfif">Whether the stream carries JFIF.</param>
    /// <param name="requested">The transform requested by the PDF dictionary.</param>
    /// <param name="compatible">Whether the compatible read mode is selected.</param>
    /// <param name="expected">The expected result.</param>
    /// <returns>A task that completes after the rule is checked.</returns>
    [Test]
    [Arguments(1, NoMarker, (int)JpegColor.Gray, false, JpegPdfColorTransform.Automatic, true, false)]
    [Arguments(ColorComponents, NoTransform, (int)JpegColor.RedGreenBlue, false, JpegPdfColorTransform.Convert, true, false)]
    [Arguments(ColorComponents, NoMarker, (int)JpegColor.RedGreenBlue, false, JpegPdfColorTransform.Automatic, true, false)]
    [Arguments(ColorComponents, NoMarker, (int)JpegColor.RedGreenBlue, false, JpegPdfColorTransform.Automatic, false, true)]
    [Arguments(ColorComponents, NoMarker, (int)JpegColor.RedGreenBlue, true, JpegPdfColorTransform.Automatic, true, true)]
    [Arguments(ColorComponents, NoMarker, (int)JpegColor.LumaChroma, false, JpegPdfColorTransform.Automatic, true, true)]
    [Arguments(ColorComponents, NoMarker, (int)JpegColor.RedGreenBlue, false, JpegPdfColorTransform.None, true, false)]
    [Arguments(ColorComponents, NoMarker, (int)JpegColor.RedGreenBlue, false, JpegPdfColorTransform.Convert, true, true)]
    [Arguments(InkComponents, NoMarker, (int)JpegColor.CyanMagentaYellowBlack, false, JpegPdfColorTransform.Automatic, true, false)]
    [Arguments(InkComponents, NoMarker, (int)JpegColor.CyanMagentaYellowBlack, false, JpegPdfColorTransform.Convert, true, true)]
    [Arguments(ColorComponents, LumaChromaTransform, (int)JpegColor.LumaChroma, false, JpegPdfColorTransform.Automatic, true, true)]
    [Arguments(InkComponents, LumaChromaBlack, (int)JpegColor.LumaChromaBlack, false, JpegPdfColorTransform.Automatic, true, true)]
    public async Task UsesTransform_MarkerAndDictionary_FollowPrecedence(
        int components,
        int adobe,
        int color,
        bool jfif,
        JpegPdfColorTransform requested,
        bool compatible,
        bool expected)
    {
        JpegHeader header = new(new(Block, Block), Block, components, (JpegColor)color, JpegMarker.StartOfFrame0, jfif, 0, 0, adobe);
        var mode = compatible ? JpegPdfReadMode.Compatible : JpegPdfReadMode.Strict;
        await Assert.That(JpegPdfImages.UsesTransform(header, requested, mode)).IsEqualTo(expected);
    }

    /// <summary>Rejects an Adobe transform that does not match the component count.</summary>
    /// <param name="components">The component count.</param>
    /// <param name="adobe">The Adobe transform.</param>
    /// <returns>A task that completes after the marker is rejected.</returns>
    [Test]
    [Arguments(ColorComponents, LumaChromaBlack)]
    [Arguments(InkComponents, LumaChromaTransform)]
    [Arguments(ColorComponents, UnknownTransform)]
    [Arguments(InkComponents, UnknownTransform)]
    [Arguments(InkComponents + 1, LumaChromaTransform)]
    [Arguments(InkComponents + 1, LumaChromaBlack)]
    [Arguments(ColorComponents, ColorComponents)]
    public async Task UsesTransform_MismatchedMarker_ThrowsNotSupported(int components, int adobe)
    {
        JpegHeader header = new(new(Block, Block), Block, components, JpegColor.RedGreenBlue, JpegMarker.StartOfFrame0, false, 0, 0, adobe);
        await Assert.That(() => JpegPdfImages.UsesTransform(header, JpegPdfColorTransform.Automatic, JpegPdfReadMode.Compatible)).Throws<NotSupportedException>();
    }

    /// <summary>Converts one pixel with the grayscale, RGB and luma-chroma rules.</summary>
    /// <param name="color">The colour interpretation.</param>
    /// <param name="red">The expected red value.</param>
    /// <param name="green">The expected green value.</param>
    /// <param name="blue">The expected blue value.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>A task that completes after the pixel is checked.</returns>
    [Test]
    [Arguments((int)JpegColor.Gray, 100, 100, 100)]
    [Arguments((int)JpegColor.WhiteIsZero, 155, 155, 155)]
    [Arguments((int)JpegColor.RedGreenBlue, 100, 128, 128)]
    [Arguments((int)JpegColor.LumaChroma, 100, 100, 100)]
    public async Task Convert_OnePixel_UsesColorRule(int color, int red, int green, int blue, CancellationToken cancellationToken)
    {
        var output = ConvertPixel((JpegColor)color, cancellationToken);
        await Assert.That(output).IsEquivalentTo(new byte[] { (byte)red, (byte)green, (byte)blue, byte.MaxValue });
    }

    /// <summary>Converts a four-component pixel with every black-channel rule, and falls back to inks for an unknown colour.</summary>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>A task that completes after the pixels are checked.</returns>
    [Test]
    public async Task Convert_InkColors_AreOpaqueAndUnknownMatchesInks(CancellationToken cancellationToken)
    {
        foreach (var color in new[] { JpegColor.LumaChromaBlack, JpegColor.AdobeCyanMagentaYellowBlack, JpegColor.CyanMagentaYellowBlack })
        {
            await Assert.That(ConvertPixel(color, cancellationToken)[ColorComponents]).IsEqualTo(byte.MaxValue);
        }

        await Assert.That(ConvertPixel((JpegColor)UnknownColor, cancellationToken)).IsEquivalentTo(ConvertPixel(JpegColor.CyanMagentaYellowBlack, cancellationToken));
    }

    /// <summary>Converts a single pixel whose planes hold 100, 128, 128 and 255.</summary>
    /// <param name="color">The colour interpretation.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>The RGBA pixel.</returns>
    private static byte[] ConvertPixel(JpegColor color, CancellationToken cancellationToken)
    {
        JpegHeader header = new(new(1, 1), Block, InkComponents, color, JpegMarker.StartOfFrame0, false, 0, 0, NoMarker);
        var output = new byte[ImageSize.PixelBytes];
        JpegPixels.Convert([Luma, Chroma, Chroma, byte.MaxValue], output, header, cancellationToken);
        return output;
    }

    /// <summary>Builds a stream with only a frame header and the segments that follow it up to the end marker.</summary>
    /// <param name="process">The start-of-frame marker.</param>
    /// <param name="precision">The sample precision.</param>
    /// <param name="components">The component count.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] FrameOnly(int process, int precision, int components)
    {
        var descriptors = new byte[components][];
        for (var index = 0; index < components; index++)
        {
            descriptors[index] = JpegTestStream.Component(index + 1, JpegTestStream.NoSampling, JpegTestStream.FirstTable);
        }

        return JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.Frame((JpegMarker)process, precision, Block, Block, descriptors),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            JpegTestStream.Entropy("00"),
            JpegTestStream.End());
    }

    /// <summary>Builds a baseline gray frame that declares zero lines until a DNL marker.</summary>
    /// <param name="entropy">The scan data.</param>
    /// <param name="dnl">The DNL segment after the scan.</param>
    /// <param name="beforeScan">Optional segments before the scan header.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] ZeroHeightStream(byte[] entropy, byte[] dnl, params byte[][] beforeScan) => JpegTestStream.Join(
        JpegTestStream.Start(),
        JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
        JpegTestStream.GrayFrame(JpegMarker.StartOfFrame0, Block, 0),
        JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
        JpegTestStream.Join(beforeScan),
        JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
        entropy,
        dnl,
        JpegTestStream.End());
}
