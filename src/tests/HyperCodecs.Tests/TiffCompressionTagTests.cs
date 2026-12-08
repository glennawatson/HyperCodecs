// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks Adobe deflate strips, luma-chroma compression choices, JPEG colour fields and workspace limits.</summary>
public sealed class TiffCompressionTagTests
{
    /// <summary>The Compression value of the Adobe deflate tag.</summary>
    private const uint AdobeDeflate = 32_946;

    /// <summary>The Compression value of the standard deflate tag.</summary>
    private const uint Deflate = 8;

    /// <summary>The gray sample of the first pixel.</summary>
    private const byte FirstGray = 10;

    /// <summary>The gray sample of the second pixel.</summary>
    private const byte SecondGray = 200;

    /// <summary>The side of the image used for luma-chroma encoding.</summary>
    private const int Side = 4;

    /// <summary>The number of samples in an RGB pixel.</summary>
    private const ulong ThreeSamples = 3;

    /// <summary>The number of samples in a four-sample pixel.</summary>
    private const ulong FourSamples = 4;

    /// <summary>The size of a segment that cannot fit beside any chroma plane.</summary>
    private const int HugeSegment = int.MaxValue;

    /// <summary>The luma-chroma image dimension used for the workspace limit.</summary>
    private const int WorkspaceSide = 100;

    /// <summary>The two gray samples of the deflate test page.</summary>
    private static readonly byte[] GrayPair = [FirstGray, SecondGray];

    /// <summary>Decodes a strip written with either deflate tag.</summary>
    /// <param name="tag">The Compression value.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the pixels are checked.</returns>
    [Test]
    [Arguments(Deflate)]
    [Arguments(AdobeDeflate)]
    public async Task Decode_DeflateStrip_ReturnsGray(uint tag, CancellationToken cancellationToken)
    {
        await using var packed = new MemoryStream();
        await using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            await zlib.WriteAsync(GrayPair, cancellationToken);
        }

        var strip = packed.ToArray();
        var file = TiffTestPage.WithStrip(
            strip,
            TiffTestEntry.Short(TiffTestPage.CompressionTag, tag),
            TiffTestEntry.Long(TiffTestPage.StripByteCounts, (ulong)strip.Length));
        var destination = new byte[TiffTestPage.OutputBytes];
        _ = TiffImages.Decode(file, 0, destination, cancellationToken);
        await Assert.That(destination[0]).IsEqualTo(FirstGray);
        await Assert.That(destination[sizeof(uint)]).IsEqualTo(SecondGray);
    }

    /// <summary>Accepts the compressions the luma-chroma writer supports and rejects the rest.</summary>
    /// <param name="compression">The requested compression.</param>
    /// <param name="valid">Whether the writer accepts it.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes after the outcome is checked.</returns>
    [Test]
    [Arguments(TiffEncodingCompression.Default, true)]
    [Arguments(TiffEncodingCompression.Uncompressed, true)]
    [Arguments(TiffEncodingCompression.Lzw, true)]
    [Arguments(TiffEncodingCompression.Deflate, true)]
    [Arguments(TiffEncodingCompression.Zstandard, true)]
    [Arguments(TiffEncodingCompression.PackBits, false)]
    [Arguments((TiffEncodingCompression)99, false)]
    public async Task EncodeLumaChroma_Compression_FollowsSupport(TiffEncodingCompression compression, bool valid, CancellationToken cancellationToken)
    {
        var pixels = new byte[Side * Side * ImageSize.PixelBytes];
        var writer = new ArrayBufferWriter<byte>();
        if (valid)
        {
            TiffImages.EncodeLumaChroma(pixels, new(Side, Side), writer, TiffChromaSubsampling.HalfBoth, compression, cancellationToken);
            await Assert.That(writer.WrittenCount).IsGreaterThan(0);
            return;
        }

        await Assert.That(() => TiffImages.EncodeLumaChroma(pixels, new(Side, Side), writer, TiffChromaSubsampling.HalfBoth, compression, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Accepts the photometric and sample count pairs TIFF JPEG supports.</summary>
    /// <param name="photo">The photometric value.</param>
    /// <param name="samples">The samples per pixel.</param>
    /// <param name="expected">The colour.</param>
    /// <returns>A task that completes after the colour is checked.</returns>
    [Test]
    [Arguments(TiffTestPage.BlackIsZero, 1UL, (int)JpegColor.Gray)]
    [Arguments(0UL, 1UL, (int)JpegColor.WhiteIsZero)]
    [Arguments(TiffTestPage.RedGreenBlue, ThreeSamples, (int)JpegColor.RedGreenBlue)]
    [Arguments(6UL, ThreeSamples, (int)JpegColor.LumaChroma)]
    public async Task ReadColor_SupportedPair_ReturnsColor(ulong photo, ulong samples, int expected) =>
        await Assert.That((int)TiffJpegLayout.ReadColor(photo, samples)).IsEqualTo(expected);

    /// <summary>Rejects each photometric value that is paired with the wrong sample count.</summary>
    /// <param name="photo">The photometric value.</param>
    /// <param name="samples">The samples per pixel.</param>
    /// <returns>A task that completes after the pair is rejected.</returns>
    [Test]
    [Arguments(TiffTestPage.BlackIsZero, ThreeSamples)]
    [Arguments(0UL, ThreeSamples)]
    [Arguments(TiffTestPage.RedGreenBlue, FourSamples)]
    [Arguments(6UL, FourSamples)]
    [Arguments(TiffTestPage.Palette, 1UL)]
    [Arguments(TiffTestPage.Mask, 1UL)]
    [Arguments(TiffTestPage.Separated, 1UL)]
    [Arguments(TiffTestPage.CieLab, 1UL)]
    [Arguments(7UL, 1UL)]
    [Arguments(9UL, 1UL)]
    [Arguments(ulong.MaxValue, 1UL)]
    public async Task ReadColor_UnsupportedPair_ThrowsNotSupported(ulong photo, ulong samples) =>
        await Assert.That(() => TiffJpegLayout.ReadColor(photo, samples)).Throws<NotSupportedException>();

    /// <summary>Rejects a workspace that would exceed the largest array.</summary>
    /// <returns>A task that completes after the workspace is rejected.</returns>
    [Test]
    public async Task Measure_HugeSegment_ThrowsInvalidData() =>
        await Assert.That(static () => TiffLumaChromaWorkspace.Measure(new(WorkspaceSide, WorkspaceSide), new(new(1, 1), false, default), HugeSegment)).Throws<InvalidDataException>();
}
