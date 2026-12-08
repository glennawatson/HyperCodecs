// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Pict;
using HyperCodecs.Images.Wmf;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the MS-WMF headers, bitmap samples, and playback of generated rasters.</summary>
public sealed class WmfEncoderTests
{
    /// <summary>Checks the complete placeable metafile against MS-WMF word counts and BGRX samples.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MixedAlphaAndOddWidth_WritesExactWmf(CancellationToken cancellationToken)
    {
        const int Width = 5;
        const int Height = 2;
        const string Source = "010203040B0C0D0E151617181F202122292A2B2CFD0203000C0D0E7F161718FF202122802A2B2C2D";
        const string Expected = "D7CDC69A000000000000050002006000000000007657"
            + "0200090000034B0000000000360000000000"
            + "0400000003010800050000000C0202000500"
            + "36000000430F2000CC00000002000500000000000200050000000000"
            + "2800000005000000FEFFFFFF01002000"
            + "000000000000000000000000000000000000000000000000"
            + "030201000D0C0B001716150021201F002B2A2900"
            + "0302FD000E0D0C0018171600222120002C2B2A00"
            + "030000000000";
        var output = new ArrayBufferWriter<byte>();

        WmfEncoder.Encode(Convert.FromHexString(Source), new(Width, Height), output, cancellationToken);

        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks that a transfer stretches to the requested viewport and returns opaque RGB.</summary>
    /// <param name="cancellationToken">Cancels encoding and rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RenderRedGreenBlueAlpha32_EmbeddedBitmap_ScalesBothAxes(CancellationToken cancellationToken)
    {
        const int SourceWidth = 2;
        const int OutputWidth = 4;
        const int OutputHeight = 2;
        const string Row = "112233FF112233FFAABBCCFFAABBCCFF";
        var source = Convert.FromHexString("11223300AABBCC80");
        var output = new ArrayBufferWriter<byte>();
        var pixels = new byte[new ImageSize(OutputWidth, OutputHeight).RedGreenBlueAlphaByteCount];

        WmfEncoder.Encode(source, new(SourceWidth, 1), output, cancellationToken);
        WmfImage.RenderRedGreenBlueAlpha32(output.WrittenSpan, OutputWidth, OutputHeight, pixels, cancellationToken);

        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo(Row + Row);
    }

    /// <summary>Checks the MS-WMF bottom-up, 24-bit layout, including nonzero row padding.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BottomUpBlueGreenRed24_IgnoresPaddingAndReordersRows(CancellationToken cancellationToken)
    {
        const int Side = 2;
        const string Source = "D7CDC69A000000000000020002006000000000007157"
            + "0200090000033F00000000002A0000000000"
            + "0400000003010800050000000C0202000200"
            + "2A000000430F2000CC00000002000200000000000200020000000000"
            + "28000000020000000200000001001800"
            + "000000000000000000000000000000000000000000000000"
            + "FF0000FFFFFFE19A0000FF00FF00FCAB"
            + "030000000000";
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];

        var actual = ImageDecoders.Decode(Convert.FromHexString(Source), pixels, cancellationToken);

        await Assert.That(actual).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("FF0000FF00FF00FF0000FFFFFFFFFFFF");
    }

    /// <summary>Rejects dimensions outside the signed WMF coordinate range before writing.</summary>
    /// <param name="oversizedWidth">Whether the width rather than the height is out of range.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Encode_DimensionOutsideSignedWord_DoesNotWrite(bool oversizedWidth, CancellationToken cancellationToken)
    {
        const int TooLarge = short.MaxValue + 1;
        var size = oversizedWidth ? new ImageSize(TooLarge, 1) : new ImageSize(1, TooLarge);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var output = new ArrayBufferWriter<byte>();

        await Assert.That(() => WmfEncoder.Encode(pixels, size, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that a cancelled encode never touches the output writer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_DoesNotWrite()
    {
        var output = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes];
        var cancellationToken = new CancellationToken(canceled: true);

        await Assert.That(() => WmfEncoder.Encode(pixels, new(1, 1), output, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks size detection and opacity for shrinkable, seeded random rasters.</summary>
    /// <param name="cancellationToken">Cancels generation and codec operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedRasters_RoundTripsRedGreenBlue(CancellationToken cancellationToken)
    {
        const int Samples = 128;
        const int MaximumWidth = 71;
        const int MaximumHeight = 19;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var rasters = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Raster(size, pixels)));
        await rasters.SampleAsync(raster => AssertRoundtripAsync(raster, cancellationToken), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Checks that placeable WMF wins over an incidental QuickDraw version marker in pixel data.</summary>
    /// <param name="cancellationToken">Cancels encoding and both image entry points.</param>
    /// <returns>A task that completes when the expected dimensions and pixels are read.</returns>
    [Test]
    public async Task Decode_PictMarkerInsidePlaceableWmf_UsesWmf(CancellationToken cancellationToken)
    {
        const int PictVersionOffset = 522;
        const int PixelOffset = PictVersionOffset - (WmfEncoder.FileOverhead - WmfRecords.RecordHeaderBytes);
        const int Blue = ImageSize.PixelBytes - sizeof(ushort);
        const int Alpha = ImageSize.PixelBytes - 1;
        var size = new ImageSize(0x1F, 0x12);
        var source = new byte[size.RedGreenBlueAlphaByteCount];
        for (var offset = Alpha; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            source[offset] = byte.MaxValue;
        }

        source[PixelOffset + Blue] = 0x11;
        source[PixelOffset + 1] = 0x01;
        var output = new ArrayBufferWriter<byte>();
        WmfEncoder.Encode(source, size, output, cancellationToken);
        await Assert.That(PictImage.Matches(output.WrittenSpan)).IsTrue();

        var decoded = new byte[source.Length];
        await Assert.That(ImageDecoders.GetSize(output.WrittenSpan, cancellationToken)).IsEqualTo(size);
        await Assert.That(ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(source)).IsTrue();
    }

    /// <summary>Compares recorded dimensions and RGB bytes after decoding the embedded bitmap.</summary>
    /// <param name="raster">The generated source raster.</param>
    /// <param name="cancellationToken">Cancels encoding and playback.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundtripAsync(Raster raster, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        WmfEncoder.Encode(raster.Pixels, raster.Size, output, cancellationToken);
        var actual = new byte[raster.Pixels.Length];
        var size = ImageDecoders.Decode(output.WrittenMemory, actual, cancellationToken);
        byte[] expected = [.. raster.Pixels];
        for (var end = ImageSize.PixelBytes - 1; end < expected.Length; end += ImageSize.PixelBytes)
        {
            expected[end] = byte.MaxValue;
        }

        await Assert.That(size).IsEqualTo(raster.Size);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>A generated image with exact packed RGBA pixels.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The source raster including arbitrary alpha bytes.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
