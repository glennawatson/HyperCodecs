// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Text;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests;

/// <summary>Checks SVG raster placement, image references and resource isolation.</summary>
public sealed class SvgEmbeddedImageTests
{
    /// <summary>The number of generated writer-to-renderer round trips.</summary>
    private const int Cases = 64;

    /// <summary>The largest side of a generated raster.</summary>
    private const int MaximumSide = 16;

    /// <summary>Checks the actual SVG writer's legacy XLink reference through the normal renderer.</summary>
    /// <param name="cancellationToken">Cancels writing or rendering.</param>
    /// <returns>A task that completes after the generated comparisons.</returns>
    [Test]
    public async Task Render_EncodedSvg_PreservesVisibleStraightRedGreenBlueAlpha(CancellationToken cancellationToken)
    {
        var images = Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(bytes => new Sample(size, bytes)));
        var count = 0;
        images.Sample(
            sample =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                count++;
                return RoundTrips(sample, cancellationToken);
            },
            seed: "0N0XIzNsQ0O2",
            iter: Cases,
            threads: 1);
        await Assert.That(count).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Checks that meet and slice use the referenced image's intrinsic aspect ratio.</summary>
    /// <param name="alignment">The image's preserveAspectRatio value.</param>
    /// <param name="expectedCornerAlpha">Whether the output's first row is filled.</param>
    /// <param name="expectedMiddleAlpha">The coverage of the centre sample row.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task that completes after checking the edge and centre.</returns>
    [Test]
    [Arguments("xMidYMid meet", 0, 128)]
    [Arguments("xMidYMid slice", 255, 255)]
    [Arguments("none", 255, 255)]
    public async Task Render_ImageWithNonmatchingAspectRatio_UsesTheSpecifiedFit(string alignment, int expectedCornerAlpha, int expectedMiddleAlpha, CancellationToken cancellationToken)
    {
        const int ViewportSide = 4;
        const int MiddleRow = 2;
        var size = new ImageSize(ViewportSide, ViewportSide);
        var uri = EncodeData(ImageFileFormat.Png, new(ViewportSide, 1), cancellationToken);
        var source = Svg($"""<image width="4" height="4" preserveAspectRatio="{alignment}" href="{uri}"/>""");
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(source, size, pixels, cancellationToken);
        await Assert.That((int)pixels[ImageSize.PixelBytes - 1]).IsEqualTo(expectedCornerAlpha);
        await Assert.That((int)pixels[(MiddleRow * ViewportSide * ImageSize.PixelBytes) + ImageSize.PixelBytes - 1]).IsEqualTo(expectedMiddleAlpha);
    }

    /// <summary>Checks auto width, transforms, local clipping and alpha for a JPEG data reference.</summary>
    /// <param name="cancellationToken">Cancels writing or rendering.</param>
    /// <returns>A task that completes after comparing the covered and clipped pixels.</returns>
    [Test]
    public async Task Render_TransformedInlineJpeg_RespectsClipping(CancellationToken cancellationToken)
    {
        const int Extent = 2;
        var uri = EncodeData(ImageFileFormat.Jpeg, new(1, 1), cancellationToken);
        var source = Svg($"""
            <defs><clipPath id="visible"><rect width="1" height="1"/></clipPath></defs>
            <image href="{uri}" transform="translate(1 0)" clip-path="url(#visible)" opacity=".5"/>
            """);
        var pixels = new byte[new ImageSize(Extent, Extent).RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(source, new(Extent, Extent), pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("00000000FFFFFF800000000000000000");
    }

    /// <summary>Verifies aligned raster composition when a vector block needs partial alpha blending.</summary>
    /// <param name="cancellationToken">Cancels writing or rendering.</param>
    /// <returns>A task that compares the result with straight-alpha source over.</returns>
    [Test]
    public async Task Render_AlignedRasterOverPaint_BlendsPartialAlpha(CancellationToken cancellationToken)
    {
        const int Width = 4;
        var size = new ImageSize(Width, 1);
        var original = Convert.FromHexString("FF000000FF0000FFFF000080FF000040");
        var encoded = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.Png, original, size, encoded, cancellationToken);
        var uri = Convert.ToBase64String(encoded.WrittenSpan);
        var source = Svg($"""<rect width="4" height="1" fill="blue"/><image href="data:image/png;base64,{uri}"/>""");
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(source, size, pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("0000FFFFFF0000FF80007FFF4000BFFF");
    }

    /// <summary>Checks that a writer-shaped document with different intrinsic dimensions still uses SVG placement.</summary>
    /// <param name="cancellationToken">Cancels encoding or rendering.</param>
    /// <returns>A task that compares the resampled raster.</returns>
    [Test]
    public async Task Render_WriterEnvelopeWithDifferentPngSize_FallsBackToPlacement(CancellationToken cancellationToken)
    {
        const int IntrinsicSide = 2;
        var header = new ArrayBufferWriter<byte>();
        var length = SvgRasterEnvelope.WriteHeader(header.GetSpan(SvgRasterEnvelope.MaximumHeaderBytes), new(1, 1));
        header.Advance(length);
        var uri = EncodeData(ImageFileFormat.Png, new(IntrinsicSide, IntrinsicSide), cancellationToken);
        header.Write(Encoding.UTF8.GetBytes(uri[(uri.IndexOf(',') + 1)..]));
        header.Write(SvgRasterEnvelope.Close);

        var pixel = new byte[ImageSize.PixelBytes];
        SvgRenderer.Render(header.WrittenMemory, new(1, 1), pixel, cancellationToken);
        await Assert.That(Convert.ToHexString(pixel)).IsEqualTo("FFFFFFFF");
    }

    /// <summary>Ensures non-data URI values are not resolved even when the legacy attribute contains inline bytes.</summary>
    /// <param name="reference">An unsupported reference.</param>
    /// <param name="cancellationToken">Cancels processing.</param>
    /// <returns>A task that completes after confirming nothing was painted.</returns>
    [Test]
    [Arguments("https://example.invalid/image.png")]
    [Arguments("file:///image.png")]
    [Arguments("data:image/svg+xml;base64,PHN2Zy8+")]
    public async Task Render_UnsupportedHref_DoesNotResolveAResource(string reference, CancellationToken cancellationToken)
    {
        var uri = EncodeData(ImageFileFormat.Png, new(1, 1), cancellationToken);
        var source = Svg($"""<image href="{reference}" xlink:href="{uri}" width="1" height="1"/>""");
        var pixel = new byte[ImageSize.PixelBytes];
        SvgRenderer.Render(source, new(1, 1), pixel, cancellationToken);
        await Assert.That(Convert.ToHexString(pixel)).IsEqualTo("00000000");
    }

    /// <summary>Checks invalid base64 and payload signature mismatches.</summary>
    /// <param name="payload">The malformed PNG data URL payload.</param>
    /// <param name="cancellationToken">Cancels processing.</param>
    /// <returns>A task that verifies the format exception.</returns>
    [Test]
    [Arguments("!bad")]
    [Arguments("QUJDRA==")]
    public async Task Render_MalformedInlinePng_ThrowsInvalidData(string payload, CancellationToken cancellationToken)
    {
        var source = Svg($"""<image href="data:image/png;base64,{payload}"/>""");
        var pixel = new byte[ImageSize.PixelBytes];
        await Assert.That(() => SvgRenderer.Render(source, new(1, 1), pixel, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Draws nothing for a hidden image.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_HiddenImage_PaintsNothing(CancellationToken cancellationToken)
    {
        var uri = EncodeData(ImageFileFormat.Png, new(1, 1), cancellationToken);
        var source = Svg($"""<image visibility="hidden" href="{uri}" width="1" height="1"/>""");
        var pixel = new byte[ImageSize.PixelBytes];

        SvgRenderer.Render(source, new(1, 1), pixel, cancellationToken);

        await Assert.That(Convert.ToHexString(pixel)).IsEqualTo("00000000");
    }

    /// <summary>Refuses a writer-shaped document whose payload is not a PNG, after trying the standalone path.</summary>
    /// <param name="payload">The payload between the data URL prefix and the closing markup.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("!!!!")]
    [Arguments("QUJDRA==")]
    public async Task Render_WriterEnvelopeWithBadPayload_ThrowsInvalidData(string payload, CancellationToken cancellationToken)
    {
        var header = new byte[SvgRasterEnvelope.MaximumHeaderBytes];
        var length = SvgRasterEnvelope.WriteHeader(header, new(1, 1));
        var source = header.AsSpan(0, length).ToArray().Concat(Encoding.UTF8.GetBytes(payload)).Concat(SvgRasterEnvelope.Close.ToArray()).ToArray();
        var pixel = new byte[ImageSize.PixelBytes];

        await Assert.That(() => SvgRenderer.Render(source, new(1, 1), pixel, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Draws nothing when the placement is empty, singular, tiny or off the canvas, and sizes from one dimension.</summary>
    /// <param name="attributes">The image attributes.</param>
    /// <param name="wrapper">The wrapping group attributes.</param>
    /// <param name="expectedPainted">Whether any pixel is painted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("width=\"0\" height=\"4\"", "", false)]
    [Arguments("width=\"4\" height=\"0\"", "", false)]
    [Arguments("width=\"4\" height=\"4\"", "transform=\"scale(0)\"", false)]
    [Arguments("width=\"1e-30\" height=\"1e-30\"", "", false)]
    [Arguments("x=\"100\" width=\"4\" height=\"4\"", "", false)]
    [Arguments("height=\"4\"", "", true)]
    [Arguments("width=\"4\"", "", true)]
    public async Task Render_ImagePlacement_PaintsOnlyWhenVisible(string attributes, string wrapper, bool expectedPainted, CancellationToken cancellationToken)
    {
        const int Side = 4;
        var uri = EncodeData(ImageFileFormat.Png, new(Side, Side), cancellationToken);
        var source = Svg($"""<g {wrapper}><image {attributes} href="{uri}"/></g>""");
        var pixels = new byte[new ImageSize(Side, Side).RedGreenBlueAlphaByteCount];

        SvgRenderer.Render(source, new(Side, Side), pixels, cancellationToken);

        await Assert.That(Array.Exists(pixels, static value => value != 0)).IsEqualTo(expectedPainted);
    }

    /// <summary>Copies whole opaque and whole transparent blocks of an aligned raster over the backdrop.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_AlignedRasterWithWholeBlocks_ReplacesOrKeepsTheBackdrop(CancellationToken cancellationToken)
    {
        const int Width = 8;
        var size = new ImageSize(Width, 1);
        var original = Convert.FromHexString("FF0000FFFF0000FFFF0000FFFF0000FF" + "00000000000000000000000000000000");
        var encoded = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.Png, original, size, encoded, cancellationToken);
        var uri = Convert.ToBase64String(encoded.WrittenSpan);
        var source = Svg($"""<rect width="8" height="1" fill="blue"/><image href="data:image/png;base64,{uri}"/>""");
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];

        SvgRenderer.Render(source, size, pixels, cancellationToken);

        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("FF0000FFFF0000FFFF0000FFFF0000FF" + "0000FFFF0000FFFF0000FFFF0000FFFF");
    }

    /// <summary>Checks direct rendering of output from the SVG writer.</summary>
    /// <param name="sample">The generated source raster.</param>
    /// <param name="token">Cancels the round trip.</param>
    /// <returns>Whether the visible samples round trip exactly.</returns>
    private static bool RoundTrips(Sample sample, CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        var (size, original) = sample;
        for (var alpha = ImageSize.PixelBytes - 1; alpha < original.Length; alpha += ImageSize.PixelBytes)
        {
            if (original[alpha] == 0)
            {
                original.AsSpan(alpha + 1 - ImageSize.PixelBytes, ImageSize.PixelBytes).Clear();
            }
        }

        SvgEncoder.Encode(original, size, output, token);
        var result = new byte[original.Length];
        SvgRenderer.Render(output.WrittenMemory, size, result, token);
        return result.AsSpan().SequenceEqual(original);
    }

    /// <summary>Creates an in-memory opaque white raster reference.</summary>
    /// <param name="format">The raster format to embed.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The inline data URL.</returns>
    private static string EncodeData(ImageFileFormat format, ImageSize size, CancellationToken token)
    {
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(byte.MaxValue);
        var encoded = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(format, pixels, size, encoded, token);
        var type = format == ImageFileFormat.Png ? "png" : "jpeg";
        return $"data:image/{type};base64,{Convert.ToBase64String(encoded.WrittenSpan)}";
    }

    /// <summary>Wraps the sample elements in an SVG document.</summary>
    /// <param name="elements">The SVG element markup.</param>
    /// <returns>The encoded SVG document.</returns>
    private static byte[] Svg(string elements) =>
        Encoding.UTF8.GetBytes($"""<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink">{elements}</svg>""");

    /// <summary>A generated raster test input.</summary>
    /// <param name="Size">The intrinsic dimensions.</param>
    /// <param name="Pixels">The packed straight-alpha samples.</param>
    private readonly record struct Sample(ImageSize Size, byte[] Pixels);
}
