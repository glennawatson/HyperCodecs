// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using static HyperCodecs.Tests.TiffTestPage;

namespace HyperCodecs.Tests;

/// <summary>Checks that the seekable stream reader validates the fields of a page and expands every sample layout it accepts.</summary>
public sealed class TiffStreamPageTests
{
    /// <summary>The Photometric value of a gray page where zero is white.</summary>
    private const uint WhiteIsZero = 0;

    /// <summary>The number of samples of a red, green, blue page.</summary>
    private const int ThreeSamples = 3;

    /// <summary>The number of samples of a page with alpha.</summary>
    private const int FourSamples = 4;

    /// <summary>The number of samples of a gray page with alpha.</summary>
    private const int TwoSamples = 2;

    /// <summary>The ExtraSamples value of associated alpha.</summary>
    private const uint AssociatedAlpha = 1;

    /// <summary>The ExtraSamples value of unassociated alpha.</summary>
    private const uint UnassociatedAlpha = 2;

    /// <summary>An ExtraSamples value that the streaming reader does not know.</summary>
    private const uint OtherExtra = 3;

    /// <summary>The Compression value of Group 3, which the packed-sample reader cannot stream.</summary>
    private const uint Group3 = 3;

    /// <summary>The Compression value of JPEG.</summary>
    private const uint Jpeg = 7;

    /// <summary>A Predictor value that is not defined.</summary>
    private const uint OtherPredictor = 3;

    /// <summary>The PlanarConfiguration value of separate planes.</summary>
    private const uint Separate = 2;

    /// <summary>The FillOrder value of least significant bit first.</summary>
    private const uint LeastSignificantFirst = 2;

    /// <summary>The SampleFormat value of signed integers.</summary>
    private const uint SignedFormat = 2;

    /// <summary>The SampleFormat value of unsigned integers.</summary>
    private const uint UnsignedFormat = 1;

    /// <summary>The bit depth of a 16-bit page.</summary>
    private const uint SixteenBits = 16;

    /// <summary>The TileWidth tag.</summary>
    private const ushort TileWidth = 322;

    /// <summary>The TileLength tag.</summary>
    private const ushort TileLength = 323;

    /// <summary>The TileOffsets tag.</summary>
    private const ushort TileOffsets = 324;

    /// <summary>The TileByteCounts tag.</summary>
    private const ushort TileByteCounts = 325;

    /// <summary>A tile edge that is not a multiple of sixteen.</summary>
    private const uint OddTile = 15;

    /// <summary>A tile edge that is a multiple of sixteen.</summary>
    private const uint TileEdge = 16;

    /// <summary>A tile width that is too wide for a managed buffer.</summary>
    private const uint HugeTile = 1_073_741_824;

    /// <summary>A value that does not fit in 32 bits.</summary>
    private const ulong BeyondLong = 1UL << 32;

    /// <summary>A value that does not fit in a signed 32-bit integer.</summary>
    private const uint BeyondInt = 0x8000_0000;

    /// <summary>The offset past the end of a stream.</summary>
    private const int PastTheEnd = 5;

    /// <summary>A sample that is half of the range.</summary>
    private const byte Half = 128;

    /// <summary>A sample that is a quarter of the range.</summary>
    private const byte Faint = 64;

    /// <summary>The PhotometricInterpretation value of a gray page where zero is black.</summary>
    private const uint BlackIsZero = 1;

    /// <summary>The Predictor value of horizontal differencing.</summary>
    private const uint Differencing = 2;

    /// <summary>The number of bytes to cut from the end of a file.</summary>
    private const int Cut = 40;

    /// <summary>The expected pixels of the associated red, green, blue, alpha strip.</summary>
    private static readonly byte[] AssociatedPixels = [Half, 0, 0, Half, 0, 0, 0, 0];

    /// <summary>The expected pixels of the associated gray and alpha strip.</summary>
    private static readonly byte[] AssociatedGrayPixels = [Half, Half, Half, Half, 0, 0, 0, 0];

    /// <summary>The expected pixels of the unassociated red, green, blue, alpha strip.</summary>
    private static readonly byte[] StraightPixels = [Faint, 0, 0, Half, 0, 0, 0, 0];

    /// <summary>The expected pixels of the red, green, blue strip.</summary>
    private static readonly byte[] OpaquePixels = [Faint, 0, 0, byte.MaxValue, Half, 0, 0, byte.MaxValue];

    /// <summary>The expected pixels of a gray strip of white then black.</summary>
    private static readonly byte[] WhiteThenBlack = [byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue, 0, 0, 0, byte.MaxValue];

    /// <summary>Gets the strip of an associated-alpha red, green, blue page: a half-transparent red pixel then a transparent one.</summary>
    private static byte[] AssociatedColourStrip => Padded(Faint, 0, 0, Half);

    /// <summary>Checks that pages whose fields the streaming reader does not support are refused as unsupported.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAsync_UnsupportedFields_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            With(Short(Photometric, Palette)),
            With(Short(PlanarConfiguration, Separate)),
            With(Short(FillOrderTag, LeastSignificantFirst)),
            With(Short(SamplesPerPixel, TwoSamples), Short(BitsPerSample, EightBits, EightBits)),
            With(Short(ExtraSamples, OtherExtra)),
            With(Short(SamplesPerPixel, ThreeSamples), Short(Photometric, RedGreenBlue), Short(BitsPerSample, EightBits)),
            With(Short(BitsPerSample, SixteenBits)),
            With(Short(SampleFormat, SignedFormat)),
            With(Short(CompressionTag, Group3)),
            With(Short(Predictor, OtherPredictor)),
            Make(true, static entries => entries.Remove(BitsPerSample)),
            Make(true, static entries => entries[BitsPerSample] = Short(BitsPerSample, EightBits, EightBits)),
        ];
        foreach (var file in files)
        {
            await Assert.That(async () => await Decode(file, cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Checks that pages with damaged strip tables, dimensions or scalars are refused as invalid data.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAsync_DamagedFields_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            Make(true, static entries => entries.Remove(StripOffsets)),
            Make(true, static entries => entries.Remove(StripByteCounts)),
            With(TiffTestEntry.Long(RowsPerStrip, 0)),
            With(TiffTestEntry.Long(ImageWidth, 0)),
            With(TiffTestEntry.Long(ImageLength, BeyondInt)),
            With(Short(SamplesPerPixel, 1, 1)),
            With(TiffTestEntry.Long(TileOffsets, TiffTestFile.DataOffset), TiffTestEntry.Long(TileByteCounts, StripLength)),
            Tiled(BeyondInt, TileEdge),
            Tiled(HugeTile, TileEdge),
        ];
        foreach (var file in files)
        {
            await Assert.That(async () => await Decode(file, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a stream that cannot be read, cannot seek or is positioned past its end is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAsync_UnusableSource_Throws(CancellationToken cancellationToken)
    {
        var file = Make(true, static _ => { });
        await using var forwardOnly = new BigTiffTestStream(true, true, false);
        await using var unreadable = new BigTiffTestStream(false, true, true);
        await using var pastTheEnd = new MemoryStream(file) { Position = file.Length + PastTheEnd };
        await Assert.That(async () => await TiffStreams.DecodeAsync(forwardOnly, new byte[OutputBytes], cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await TiffStreams.DecodeAsync(unreadable, new byte[OutputBytes], cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await TiffStreams.DecodeAsync(pastTheEnd, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a stream that ends before the length it reports is refused as truncated.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAsync_StreamShorterThanItsLength_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Make(true, static _ => { });
        await using var shortStream = new ShortReadStream(file[..^Cut], file.Length);
        await Assert.That(async () => await TiffStreams.DecodeAsync(shortStream, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a segment too wide for a managed buffer, and a compression that does not fit in 32 bits, are refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAsync_BigTiffWithHugeValues_Throws(CancellationToken cancellationToken)
    {
        var compression = MakeBig(static entries => entries[CompressionTag] = TiffTestEntry.Long8(CompressionTag, BeyondLong));
        var bilevelCompression = MakeBig(static entries =>
        {
            entries[CompressionTag] = TiffTestEntry.Long8(CompressionTag, BeyondLong);
            entries[BitsPerSample] = TiffTestEntry.Short(BitsPerSample, 1);
        });
        var bits = MakeBig(static entries => entries[BitsPerSample] = TiffTestEntry.Long8(BitsPerSample, BeyondLong));
        await Assert.That(async () => await Decode(compression, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(async () => await DecodeBilevel(bilevelCompression, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(async () => await Decode(bits, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(() => Task.FromResult(TiffImages.Decode(bits, 0, new byte[OutputBytes], cancellationToken))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that bilevel pages that are not unsigned, undifferenced one-bit gray are refused as unsupported.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeBilevelAsync_UnsupportedPage_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            Bilevel(Short(Photometric, RedGreenBlue)),
            Bilevel(Short(BitsPerSample, EightBits)),
            Bilevel(Short(SamplesPerPixel, TwoSamples)),
            Bilevel(Short(SampleFormat, SignedFormat)),
            Bilevel(Short(PlanarConfiguration, OtherPredictor)),
            Bilevel(Short(Predictor, Differencing)),
            Bilevel(Short(CompressionTag, Jpeg)),
            Bilevel(Tiles(OddTile, TileEdge)),
            Bilevel(Tiles(TileEdge, OddTile)),
        ];
        foreach (var file in files)
        {
            await Assert.That(async () => await DecodeBilevel(file, cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Checks that every accepted layout of colour and alpha is expanded to straight red, green, blue, alpha.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAsync_SampleLayouts_ExpandToStraightPixels(CancellationToken cancellationToken)
    {
        var associated = Colour(AssociatedColourStrip, FourSamples, Short(ExtraSamples, AssociatedAlpha));
        var associatedGray = WithStrip(Padded(Faint, Half), Short(SamplesPerPixel, TwoSamples), Short(BitsPerSample, EightBits, EightBits), Short(ExtraSamples, AssociatedAlpha));
        var straight = Colour(AssociatedColourStrip, FourSamples, Short(ExtraSamples, UnassociatedAlpha));
        var opaque = Colour(AssociatedColourStrip, ThreeSamples);
        var inverted = WithStrip(Padded(0, byte.MaxValue), Short(Photometric, WhiteIsZero));
        var explicitUnsigned = WithStrip(Padded(byte.MaxValue, 0), Short(Photometric, BlackIsZero), Short(SampleFormat, UnsignedFormat));
        await Assert.That(await Decode(associated, cancellationToken)).IsEquivalentTo(AssociatedPixels);
        await Assert.That(await Decode(associatedGray, cancellationToken)).IsEquivalentTo(AssociatedGrayPixels);
        await Assert.That(await Decode(straight, cancellationToken)).IsEquivalentTo(StraightPixels);
        await Assert.That(await Decode(opaque, cancellationToken)).IsEquivalentTo(OpaquePixels);
        await Assert.That(await Decode(inverted, cancellationToken)).IsEquivalentTo(WhiteThenBlack);
        await Assert.That(await Decode(explicitUnsigned, cancellationToken)).IsEquivalentTo(WhiteThenBlack);
    }

    /// <summary>Pads the start of a strip with zeros to the length that the pages declare.</summary>
    /// <param name="head">The first bytes of the strip.</param>
    /// <returns>The strip.</returns>
    private static byte[] Padded(params byte[] head)
    {
        var strip = new byte[StripLength];
        head.CopyTo(strip, 0);
        return strip;
    }

    /// <summary>Decodes a page through the red, green, blue, alpha stream reader.</summary>
    /// <param name="file">The TIFF file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded pixels.</returns>
    private static async Task<byte[]> Decode(byte[] file, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream(file);
        var output = new byte[OutputBytes];
        _ = await TiffStreams.DecodeAsync(stream, output, cancellationToken);
        return output;
    }

    /// <summary>Decodes a page through the bilevel stream reader.</summary>
    /// <param name="file">The TIFF file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed rows.</returns>
    private static async Task<byte[]> DecodeBilevel(byte[] file, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream(file);
        var output = new byte[1];
        _ = await TiffStreams.DecodeBilevelAsync(stream, output, cancellationToken);
        return output;
    }

    /// <summary>Makes a page of one tile with the given size.</summary>
    /// <param name="width">The tile width.</param>
    /// <param name="height">The tile height.</param>
    /// <returns>The file.</returns>
    private static byte[] Tiled(uint width, uint height) => With(Tiles(width, height));

    /// <summary>Makes the entries of a page of one tile with the given size.</summary>
    /// <param name="width">The tile width.</param>
    /// <param name="height">The tile height.</param>
    /// <returns>The tile entries.</returns>
    private static TiffTestEntry[] Tiles(uint width, uint height) =>
    [
        TiffTestEntry.Long(TileOffsets, TiffTestFile.DataOffset),
        TiffTestEntry.Long(TileByteCounts, StripLength),
        TiffTestEntry.Long(TileWidth, width),
        TiffTestEntry.Long(TileLength, height),
    ];

    /// <summary>Makes a one-bit page with the given entries set.</summary>
    /// <param name="changes">The entries to set.</param>
    /// <returns>The file.</returns>
    private static byte[] Bilevel(params TiffTestEntry[] changes) => With([Short(BitsPerSample, 1), .. changes]);

    /// <summary>Makes a red, green, blue page of eight-bit samples with the given strip.</summary>
    /// <param name="strip">The strip bytes.</param>
    /// <param name="samples">The number of samples per pixel.</param>
    /// <param name="others">The other entries to set.</param>
    /// <returns>The file.</returns>
    private static byte[] Colour(byte[] strip, int samples, params TiffTestEntry[] others)
    {
        var bits = new ulong[samples];
        Array.Fill(bits, EightBits);
        return WithStrip(strip, [Short(Photometric, RedGreenBlue), Short(SamplesPerPixel, (ulong)samples), Short(BitsPerSample, bits), .. others]);
    }

    /// <summary>Makes a directory entry holding shorts.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">The values.</param>
    /// <returns>The entry.</returns>
    private static TiffTestEntry Short(ushort tag, params ulong[] values) => TiffTestEntry.Short(tag, values);
}
