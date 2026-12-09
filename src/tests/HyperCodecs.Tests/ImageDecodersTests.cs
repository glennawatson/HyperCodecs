// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using HyperCodecs.Checksums;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks still images against files produced by independent encoders.</summary>
public sealed class ImageDecodersTests
{
    /// <summary>The lossless RGB gradient fixture.</summary>
    private const string GradientFile = "image-gradient-rgb.png";

    /// <summary>The number of bytes in a packed RGBA pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The width of the viewport in the SVG tests.</summary>
    private const int ViewportWidth = 8;

    /// <summary>The height of the viewport in the SVG tests.</summary>
    private const int ViewportHeight = 4;

    /// <summary>The first pixel inside the SVG view box after centring.</summary>
    private const int SvgLeftEdge = 2;

    /// <summary>The permitted channel difference between JPEG and the original gradient.</summary>
    private const int JpegTolerance = 8;

    /// <summary>Gets a rectangle with a nonzero view box origin and a different viewport aspect ratio.</summary>
    private static ReadOnlySpan<byte> ViewBoxSvg =>
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="5 5 2 2"><rect x="5" y="5" width="2" height="2" fill="#a020c0"/></svg>"""u8;

    /// <summary>Compares lossless decoded pixels with the independent decoder's checksum.</summary>
    /// <param name="name">The input raster fixture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(GradientFile)]
    [Arguments("image-gradient-split-idat.png")]
    [Arguments("image-indexed-adam7.png")]
    [Arguments("image-gif87a.gif")]
    [Arguments("image-gif89a.gif")]
    [Arguments("image-lzw-le.tif")]
    [Arguments("image-packbits-be.tif")]
    [Arguments("image-group4.tif")]
    public async Task LosslessImagesMatchReference(string name)
    {
        var token = CancellationToken.None;
        var path = Fixture(name);
        var source = await File.ReadAllBytesAsync(path, token);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", token);
        var size = ImageDecoders.GetSize(source, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(source, output, token);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Reads a second TIFF page without decoding the first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TiffDecodesLaterPage()
    {
        const int PageCount = 2;
        var token = CancellationToken.None;
        var path = Fixture("image-pages.tif");
        var source = await File.ReadAllBytesAsync(path, token);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", token);
        await Assert.That(TiffImages.GetPageCount(source, token)).IsEqualTo(PageCount);
        var size = TiffImages.GetSize(source, 1, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = TiffImages.Decode(source, 1, output, token);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Checks interleaved 4:2:0 JPEG output against the original RGB pixels within rounding and compression error.</summary>
    /// <param name="name">The JPEG encoding of the gradient.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("image-baseline.jpg")]
    [Arguments("image-progressive.jpg")]
    public async Task JpegPreservesGradientColors(string name)
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(name), token);
        var png = await File.ReadAllBytesAsync(Fixture(GradientFile), token);
        var size = ImageDecoders.GetSize(source, token);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        var expected = new byte[actual.Length];
        var decoded = ImageDecoders.Decode(source, actual, token);
        var referenceSize = ImageDecoders.Decode(png, expected, token);
        await Assert.That(decoded).IsEqualTo(referenceSize);
        await Assert.That(MaximumDifference(actual, expected)).IsLessThanOrEqualTo(JpegTolerance);
    }

    /// <summary>Rejects a JPEG that ends without the end-of-image marker.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JpegRejectsMissingEndMarker()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture("image-baseline.jpg"), token);
        var size = ImageDecoders.GetSize(source, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source.AsMemory(0, source.Length - sizeof(ushort)), output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that corrupt PNG chunk checksums are detected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PngRejectsCorruptChunkChecksum()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(GradientFile), token);
        var size = ImageDecoders.GetSize(source, token);
        source[^1] ^= 1;
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a correctly framed image whose zlib checksum trailer is incomplete.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PngRejectsTruncatedZlibTrailer()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(GradientFile), token);
        var size = ImageDecoders.GetSize(source, token);
        var shortened = TruncateIdat(source, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(shortened, output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the default aspect ratio centres both plain SVG and SVGZ.</summary>
    /// <param name="compressed">Whether to wrap the SVG in gzip.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SvgViewBoxMapsIntoViewport(bool compressed)
    {
        var source = compressed ? CompressSvg() : ViewBoxSvg.ToArray();
        var size = new ImageSize(ViewportWidth, ViewportHeight);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        SvgRenderer.Render(source, size, output, CancellationToken.None);
        byte[] purple = [0xA0, 0x20, 0xC0, byte.MaxValue];
        await Assert.That(output[..PixelBytes]).IsEquivalentTo(new byte[PixelBytes]);
        await Assert.That(output.AsSpan(SvgLeftEdge * PixelBytes, PixelBytes).SequenceEqual(purple)).IsTrue();
        await Assert.That(output[^PixelBytes..]).IsEquivalentTo(new byte[PixelBytes]);
    }

    /// <summary>Computes the largest byte difference between two reference buffers.</summary>
    /// <param name="actual">The decoded pixels.</param>
    /// <param name="expected">The reference pixels.</param>
    /// <returns>The largest absolute difference.</returns>
    private static int MaximumDifference(ReadOnlySpan<byte> actual, ReadOnlySpan<byte> expected)
    {
        var maximum = 0;
        for (var index = 0; index < actual.Length; index++)
        {
            maximum = Math.Max(maximum, Math.Abs(actual[index] - expected[index]));
        }

        return maximum;
    }

    /// <summary>Builds an SVGZ stream from the SVG sample.</summary>
    /// <returns>The compressed document.</returns>
    private static byte[] CompressSvg()
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(ViewBoxSvg);
        }

        return output.ToArray();
    }

    /// <summary>Removes the final data byte from a single-IDAT PNG and recalculates the chunk checksum.</summary>
    /// <param name="source">The encoded fixture.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <returns>The shortened PNG with correct chunk framing.</returns>
    private static byte[] TruncateIdat(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var position = sizeof(ulong);
        var chunk = PngChunk.Read(source, ref position, cancellationToken);
        while (chunk.Type != PngChunk.ImageData)
        {
            chunk = PngChunk.Read(source, ref position, cancellationToken);
        }

        var result = new byte[source.Length - 1];
        var length = chunk.Length - 1;
        var cyclicRedundancyCheckOffset = chunk.Offset + length;
        source[..cyclicRedundancyCheckOffset].CopyTo(result);
        source[(cyclicRedundancyCheckOffset + 1)..].CopyTo(result.AsSpan(cyclicRedundancyCheckOffset));
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(chunk.Offset - PngChunk.DataOffset), length);
        var cyclicRedundancyCheck = CyclicRedundancyCheck32.Compute(result.AsSpan(chunk.Offset - sizeof(uint), length + sizeof(uint)), cancellationToken);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(cyclicRedundancyCheckOffset), cyclicRedundancyCheck);
        return result;
    }

    /// <summary>Finds an image fixture alongside the test assembly.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The input path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
