// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks GIF import pixels without applying playback to the logical screen.</summary>
public sealed class GifFirstImageTests
{
    /// <summary>A one-pixel opaque GIF with an asymmetric RGB palette entry.</summary>
    private const string Opaque = "474946383761010001008000001A2B3CFEDCBA2C00000000010001000002024401003B";

    /// <summary>A one-pixel GIF without either table, using fallback index one.</summary>
    private const string DefaultPalette = "474946383761010001000000002C00000000010001000002024C01003B";

    /// <summary>A transparent first palette entry with distinct RGB components.</summary>
    private const string Transparent = "474946383961010001008000001A2B3CFEDCBA21F90401000000002C00000000010001000002024401003B";

    /// <summary>A one-pixel local table image at the centre of a 3 by 3 logical screen.</summary>
    private const string Offset = "47494638376103000300800100000000D0201F2C01000100010001008010ABCF00000002024401003B";

    /// <summary>A row spanning the full width but not the full height.</summary>
    private const string MiddleRow = "47494638376101000300800100000000D0201F2C00000100010001008010ABCF00000002024401003B";

    /// <summary>A five-row interlaced image whose stored rows are not already in display order.</summary>
    private const string Interlaced = "474946383761010005008000001A2B3CFEDCBA2C000000000100050040020504C3104401003B";

    /// <summary>A frame clipped at the right edge with a transparent, out-of-range palette index.</summary>
    private const string ClippedTransparent = "474946383961020001008000001A2B3CFEDCBA21F90401000003002C01000000020001000002029C0A003B";

    /// <summary>An image with two missing palette indices that alias the RGB of the transparent entry.</summary>
    private const string ClampedOpaqueSamples = "474946383961020001008000001A2B3CFEDCBA21F90401000001002C00000000020001000002029C0A003B";

    /// <summary>A two-pixel GIF missing its final pixel and LZW end code.</summary>
    private const string Incomplete = "474946383961020001008000001A2B3CFEDCBA2C00000000020001000002010C003B";

    /// <summary>A dictionary string that expands beyond the last pixel.</summary>
    private const string ExcessPixels = "474946383961020001008000001A2B3CFEDCBA2C00000000020001000002028C0B003B";

    /// <summary>A recovered leading code whose first dictionary string uses an unwritten prefix.</summary>
    private const string UnwrittenPrefix = "474946383961040001008000001A2B3CFEDCBA2C0000000004000100000202BC0B003B";

    /// <summary>An interlaced frame declaring five rows on a three-row screen.</summary>
    private const string ClippedInterlaced = "474946383761010003008000001A2B3CFEDCBA2C000000000100050040020504C3104401003B";

    /// <summary>An image outside the screen's horizontal and vertical extent.</summary>
    private const string OutsideScreen = "474946383761010001008000001A2B3CFEDCBA2C02000200010001000002024401003B";

    /// <summary>The byte used to check that the decoder leaves an unused destination suffix alone.</summary>
    private const byte Canary = 0xA5;

    /// <summary>Checks direct opaque RGB and BGRA values, including the fallback colour table.</summary>
    /// <param name="hexadecimal">The complete GIF data stream.</param>
    /// <param name="redGreenBlue">The expected RGB bytes.</param>
    /// <param name="blueGreenRedAlpha">The expected BGRA bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(Opaque, "1A2B3C", "3C2B1AFF")]
    [Arguments(DefaultPalette, "FFFFFF", "FFFFFFFF")]
    public async Task Decode_OpaqueImage_MatchesNativeByteOrders(string hexadecimal, string redGreenBlue, string blueGreenRedAlpha, CancellationToken cancellationToken)
    {
        var image = GifImages.OpenFirstImage(Convert.FromHexString(hexadecimal), cancellationToken);
        var redGreenBluePixels = new byte[image.RedGreenBlue24ByteCount + 1];
        var blueGreenRedAlphaPixels = new byte[image.Size.RedGreenBlueAlphaByteCount + 1];
        redGreenBluePixels[^1] = Canary;
        blueGreenRedAlphaPixels[^1] = Canary;
        image.DecodeRedGreenBlue24(redGreenBluePixels, cancellationToken);
        image.DecodeBlueGreenRedAlpha32(blueGreenRedAlphaPixels, cancellationToken);
        var size = image.Size;
        var opaque = image.IsOpaque;

        await Assert.That(size).IsEqualTo(new(1, 1));
        await Assert.That(opaque).IsTrue();
        await Assert.That(Convert.ToHexString(redGreenBluePixels.AsSpan(0, redGreenBluePixels.Length - 1))).IsEqualTo(redGreenBlue);
        await Assert.That(Convert.ToHexString(blueGreenRedAlphaPixels.AsSpan(0, blueGreenRedAlphaPixels.Length - 1))).IsEqualTo(blueGreenRedAlpha);
        await Assert.That(redGreenBluePixels[^1]).IsEqualTo(Canary);
        await Assert.That(blueGreenRedAlphaPixels[^1]).IsEqualTo(Canary);
    }

    /// <summary>Checks the alpha channel and local table without painting the global background.</summary>
    /// <param name="hexadecimal">The complete GIF data stream.</param>
    /// <param name="pixels">The expected BGRA raster including the transparent canvas.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(Transparent, "3C2B1A00")]
    [Arguments(Offset, "00000000000000000000000000000000CFAB10FF00000000000000000000000000000000")]
    [Arguments(MiddleRow, "00000000CFAB10FF00000000")]
    public async Task DecodeBlueGreenRedAlpha32_TransparentImageOrCanvas_PreservesStraightAlpha(string hexadecimal, string pixels, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(hexadecimal);
        var image = GifImages.OpenFirstImage(source, cancellationToken);
        var output = new byte[image.Size.RedGreenBlueAlphaByteCount];
        output.AsSpan().Fill(Canary);
        image.DecodeBlueGreenRedAlpha32(output, cancellationToken);
        var opaque = image.IsOpaque;
        var redGreenBlue = new byte[image.RedGreenBlue24ByteCount];

        await Assert.That(opaque).IsFalse();
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(pixels);
        await Assert.That(() => GifImages.OpenFirstImage(source, cancellationToken).DecodeRedGreenBlue24(redGreenBlue, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(redGreenBlue.AsSpan().ContainsAnyExcept((byte)0)).IsFalse();
    }

    /// <summary>Checks direct RGB output maps interlaced storage rows to display order.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task DecodeRedGreenBlue24_InterlacedImage_WritesDisplayOrder(CancellationToken cancellationToken)
    {
        var image = GifImages.OpenFirstImage(Convert.FromHexString(Interlaced), cancellationToken);
        var output = new byte[image.RedGreenBlue24ByteCount];
        image.DecodeRedGreenBlue24(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("1A2B3C1A2B3CFEDCBA1A2B3CFEDCBA");
    }

    /// <summary>Checks that the importer stops before a malformed following block but consumes the first terminator.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task Decode_CompleteFirstImageWithMalformedTail_DoesNotReadTail(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(Opaque);
        source[^1] = byte.MaxValue;
        var output = new byte[ImageSize.PixelBytes];
        GifImages.OpenFirstImage(source, cancellationToken).DecodeBlueGreenRedAlpha32(output, cancellationToken);

        await Assert.That(Convert.ToHexString(output)).IsEqualTo("3C2B1AFF");
        await Assert.That(() => GifImage.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
        const int TerminatorAndTrailer = 2;
        await Assert.That(() => GifImages.OpenFirstImage(source.AsSpan(0, source.Length - TerminatorAndTrailer), cancellationToken)
            .DecodeBlueGreenRedAlpha32(output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a short destination and source overlap before mutating either buffer.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task Decode_InvalidDestination_RejectsBeforeWriting(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(Opaque);
        await Assert.That(() => GifImages.OpenFirstImage(source, cancellationToken).DecodeRedGreenBlue24([], cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => GifImages.OpenFirstImage(source, cancellationToken).DecodeBlueGreenRedAlpha32(source, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(Convert.ToHexString(source)).IsEqualTo(Opaque);
        await Assert.That(() => default(GifFirstImage).DecodeBlueGreenRedAlpha32([], cancellationToken)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks that PDF recovery preserves clipped pixels and raw transparency indices.</summary>
    /// <param name="hexadecimal">The encoded GIF.</param>
    /// <param name="expected">The expected BGRA bytes.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(ClippedTransparent, "00000000BADCFE00")]
    [Arguments(ClampedOpaqueSamples, "BADCFEFFBADCFEFF")]
    [Arguments(OutsideScreen, "00000000")]
    public async Task DecodePdfImage_ClipsAndClamps_PreservesAlpha(string hexadecimal, string expected, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(hexadecimal);
        var raster = GifImages.OpenFirstImage(source, GifFirstImageReadMode.PdfCompatible, cancellationToken);
        var output = new byte[raster.Size.RedGreenBlueAlphaByteCount];
        output.AsSpan().Fill(Canary);
        raster.DecodeBlueGreenRedAlpha32(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
        await Assert.That(() => GifImages.OpenFirstImage(source, cancellationToken).DecodeBlueGreenRedAlpha32(output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that PDF import writes direct RGB when a clipped or recovered image covers the screen.</summary>
    /// <param name="hexadecimal">The encoded GIF.</param>
    /// <param name="expected">The expected RGB bytes.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(Incomplete, "FEDCBA1A2B3C")]
    [Arguments(ExcessPixels, "FEDCBAFEDCBA")]
    [Arguments(UnwrittenPrefix, "1A2B3C1A2B3C1A2B3CFEDCBA")]
    [Arguments(ClippedInterlaced, "1A2B3C1A2B3CFEDCBA")]
    public async Task DecodePdfImage_FillsOpaqueScreen_WritesRedGreenBlue(string hexadecimal, string expected, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(hexadecimal);
        var raster = GifImages.OpenFirstImage(source, GifFirstImageReadMode.PdfCompatible, cancellationToken);
        var opaque = raster.IsOpaque;
        var output = new byte[raster.RedGreenBlue24ByteCount];
        raster.DecodeRedGreenBlue24(output, cancellationToken);
        await Assert.That(opaque).IsTrue();
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
        await Assert.That(() => GifImages.OpenFirstImage(source, cancellationToken).DecodeRedGreenBlue24(output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that recovery still rejects absent palettes and physically missing sub-block terminators.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task DecodePdfImage_InvalidFramingOrNoPalette_Throws(CancellationToken cancellationToken)
    {
        const int TerminatorAndTrailer = 2;
        var source = Convert.FromHexString(Incomplete);
        var output = new byte[source.Length];
        await Assert.That(() => GifImages.OpenFirstImage(Convert.FromHexString(DefaultPalette), GifFirstImageReadMode.PdfCompatible, cancellationToken)
            .DecodeBlueGreenRedAlpha32(output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => GifImages.OpenFirstImage(source.AsSpan(0, source.Length - TerminatorAndTrailer), GifFirstImageReadMode.PdfCompatible, cancellationToken)
            .DecodeBlueGreenRedAlpha32(output, cancellationToken)).Throws<InvalidDataException>();
    }
}
