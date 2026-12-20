// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using System.Xml;
using CsCheck;
using HyperCodecs.Compat;
using HyperCodecs.Images;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests;

/// <summary>Checks SVG XML geometry and the lossless PNG embedded in the image element.</summary>
public sealed class SvgEncoderTests
{
    /// <summary>The longest side of a generated raster.</summary>
    private const int MaximumSide = 33;

    /// <summary>The number of generated SVG round trips.</summary>
    private const int Cases = 96;

    /// <summary>The generated-case time limit in milliseconds.</summary>
    private const int CaseTimeoutMilliseconds = 30_000;

    /// <summary>The RFC 2397 prefix for the payload type.</summary>
    private const string PngData = "data:image/png;base64,";

    /// <summary>The SVG 1.1 namespace for elements.</summary>
    private const string Svg = "http://www.w3.org/2000/svg";

    /// <summary>The SVG 1.1 link namespace for the image source.</summary>
    private const string XLink = "http://www.w3.org/1999/xlink";

    /// <summary>Checks SVGZ decompresses to exactly the ordinary SVG document.</summary>
    /// <param name="cancellationToken">Cancels encoding and decompression.</param>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task EncodeSvgz_WrapsSvgInGzip(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        var pixels = Convert.FromHexString("2A451E80");
        var svg = new ArrayBufferWriter<byte>();
        var svgz = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.Svg, pixels, size, svg, cancellationToken);
        ImageEncoders.Encode(".svgz", pixels, size, svgz, cancellationToken);

        await using var input = MemoryInput.Open(svgz.WrittenMemory);
        await using var gzip = new GZipStream(input, CompressionMode.Decompress);
        await using var output = new MemoryStream();
        await gzip.CopyToAsync(output, cancellationToken);
        await Assert.That(svg.WrittenSpan.SequenceEqual(output.ToArray())).IsTrue();
    }

    /// <summary>Checks that the writer appends a root SVG and places a lossless image in its viewport.</summary>
    /// <param name="cancellationToken">Cancels the encoding and payload decode.</param>
    /// <returns>A task that completes when the document and pixels match.</returns>
    [Test]
    public async Task Encode_StraightRedGreenBlueAlpha_WritesSizedSvgWithEmbeddedPng(CancellationToken cancellationToken)
    {
        const int Columns = 3;
        const int Rows = 2;
        var size = new ImageSize(Columns, Rows);
        var pixels = Convert.FromHexString("C012340001E02080010A7001AA0188FF9080AA0233C2F6FE");
        var output = new ArrayBufferWriter<byte>();
        var prefix = "prefix"u8;
        output.Write(prefix);
        SvgEncoder.Encode(pixels, size, output, cancellationToken);

        var appended = output.WrittenSpan[..prefix.Length].SequenceEqual(prefix);
        var document = output.WrittenMemory[prefix.Length..];
        await Assert.That(appended).IsTrue();
        await using var input = MemoryInput.Open(document);
        using var reader = XmlReader.Create(input, new XmlReaderSettings { Async = true });
        await Assert.That(await reader.MoveToContentAsync()).IsEqualTo(XmlNodeType.Element);
        await Assert.That(reader.LocalName).IsEqualTo("svg");
        await Assert.That(reader.NamespaceURI).IsEqualTo(Svg);
        await Assert.That(reader.GetAttribute("version")).IsEqualTo("1.1");
        await Assert.That(reader.GetAttribute("viewBox")).IsEqualTo("0 0 3 2");
        await Assert.That(XmlConvert.ToInt32(Required.Value(reader.GetAttribute("width")))).IsEqualTo(Columns);
        await Assert.That(XmlConvert.ToInt32(Required.Value(reader.GetAttribute("height")))).IsEqualTo(Rows);
        await Assert.That(reader.ReadToDescendant("image", Svg)).IsTrue();
        await Assert.That(reader.Depth).IsEqualTo(1);
        await Assert.That(XmlConvert.ToInt32(Required.Value(reader.GetAttribute("width")))).IsEqualTo(Columns);
        await Assert.That(XmlConvert.ToInt32(Required.Value(reader.GetAttribute("height")))).IsEqualTo(Rows);
        await Assert.That(DecodePixels(reader, size, pixels, cancellationToken)).IsTrue();
        await Assert.That(FinishDocument(reader)).IsTrue();
    }

    /// <summary>Checks base64 boundaries across a PNG with several IDAT chunks.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding the generated raster.</param>
    /// <returns>A task that completes when all RGBA bytes match.</returns>
    [Test]
    public async Task Encode_MultiplePngChunks_PreservesEverySample(CancellationToken cancellationToken)
    {
        const int Columns = 257;
        const int Rows = 79;
        const int Seed = 21_392;
        var size = new ImageSize(Columns, Rows);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        random.NextBytes(pixels);
        await Assert.That(RoundTrips(new(size, pixels), cancellationToken)).IsTrue();
    }

    /// <summary>Checks lossless round trips over varied dimensions and arbitrary RGBA bytes.</summary>
    /// <param name="cancellationToken">Cancels generation, encoding and decoding.</param>
    /// <returns>A task that completes after the bounded generated cases.</returns>
    [Test]
    [Timeout(CaseTimeoutMilliseconds)]
    public async Task Encode_GeneratedImages_PreservesPhysicalRedGreenBlueAlphaBytes(CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        var tested = 0;
        var images = Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], static (columns, rows) => new ImageSize(columns, rows))
            .SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Sample(size, pixels)));
        images.Sample(
            sample =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                tested++;
                return RoundTrips(sample, cancellationToken);
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(tested).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Checks that cancellation before encoding leaves the destination untouched.</summary>
    /// <returns>A task that completes after cancellation is observed.</returns>
    [Test]
    public async Task Encode_PreCancelledInput_DoesNotWriteXml()
    {
        var output = new ArrayBufferWriter<byte>();
        var cancellationToken = new CancellationToken(canceled: true);
        await Assert.That(() => SvgEncoder.Encode([0x01, 0x02, 0x03, 0x04], new(1, 1), output, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Extracts and tests the generated PNG without using the SVG renderer.</summary>
    /// <param name="sample">The raster to preserve.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether the dimensions and physical pixels survive.</returns>
    private static bool RoundTrips(Sample sample, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        SvgEncoder.Encode(sample.Pixels, sample.Size, output, cancellationToken);
        using var input = MemoryInput.Open(output.WrittenMemory);
        using var reader = XmlReader.Create(input);
        return reader.MoveToContent() == XmlNodeType.Element && reader.ReadToDescendant("image", Svg)
            && DecodePixels(reader, sample.Size, sample.Pixels, cancellationToken) && FinishDocument(reader);
    }

    /// <summary>Validates the trailing XML and checks that no more elements follow the image.</summary>
    /// <param name="reader">The XML reader positioned on the image element.</param>
    /// <returns>True if the image is the last element.</returns>
    private static bool FinishDocument(XmlReader reader)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Decodes the standard data URL and compares the PNG to the expected input.</summary>
    /// <param name="image">The SVG image element.</param>
    /// <param name="size">The expected dimensions.</param>
    /// <param name="expected">The input, including colour values under alpha zero.</param>
    /// <param name="cancellationToken">Cancels checking the payload.</param>
    /// <returns>Whether the PNG contains the exact input image.</returns>
    private static bool DecodePixels(XmlReader image, ImageSize size, byte[] expected, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var href = image.GetAttribute("href", XLink).AsSpan();
        if (!href.StartsWith(PngData, StringComparison.Ordinal))
        {
            return false;
        }

        var payload = href[PngData.Length..];
        var png = new byte[payload.Length];
        if (!Convert.TryFromBase64Chars(payload, png, out var length))
        {
            return false;
        }

        var actual = new byte[expected.Length];
        var dimensions = ImageDecoders.Decode(png.AsMemory(0, length), actual, cancellationToken);
        return dimensions == size && actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>A generated raster for the lossless property.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The packed RGBA channels.</param>
    private sealed record Sample(ImageSize Size, byte[] Pixels);
}
