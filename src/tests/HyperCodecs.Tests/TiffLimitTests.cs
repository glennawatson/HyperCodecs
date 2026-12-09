// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;
using static HyperCodecs.Tests.TiffTestPage;

namespace HyperCodecs.Tests;

/// <summary>Checks the limits of the TIFF readers: fill order, sample depths, huge dimensions, ranges outside the file and planar alpha.</summary>
public sealed class TiffLimitTests
{
    /// <summary>The TileWidth tag.</summary>
    private const ushort TileWidth = 322;

    /// <summary>The TileLength tag.</summary>
    private const ushort TileLength = 323;

    /// <summary>The TileOffsets tag.</summary>
    private const ushort TileOffsets = 324;

    /// <summary>The TileByteCounts tag.</summary>
    private const ushort TileByteCounts = 325;

    /// <summary>The LumaChromaSubsampling tag.</summary>
    private const ushort Subsampling = 530;

    /// <summary>The PhotometricInterpretation value of luma and chroma.</summary>
    private const uint LumaChroma = 6;

    /// <summary>The side of the JPEG blocks in the fixtures.</summary>
    private const int BlockSide = 8;

    /// <summary>The offset from a frame marker prefix to the sampling byte of the first component.</summary>
    private const int FirstSamplingOffset = 11;

    /// <summary>The number of bytes that describe one component in a frame header.</summary>
    private const int ComponentBytes = 3;

    /// <summary>A sampling byte of two by two.</summary>
    private const byte DoubledSampling = 0x22;

    /// <summary>The number of samples of a luma and chroma page.</summary>
    private const int ThreeSamples = 3;

    /// <summary>The number of samples of a page with alpha.</summary>
    private const int FourSamples = 4;

    /// <summary>The Predictor value of horizontal differencing.</summary>
    private const uint Differencing = 2;

    /// <summary>The FillOrder value that no standard defines.</summary>
    private const uint BadFillOrder = 3;

    /// <summary>The FillOrder value of least significant bit first.</summary>
    private const uint LeastSignificantFirst = 2;

    /// <summary>A tile edge that makes a segment too large for one buffer.</summary>
    private const uint HugeTile = 1_073_741_824;

    /// <summary>A strip offset beyond the end of any test file.</summary>
    private const ulong FarOffset = 100_000;

    /// <summary>A value that does not fit in 32 bits.</summary>
    private const ulong BeyondLong = 1UL << 32;

    /// <summary>The ExtraSamples value of associated alpha.</summary>
    private const ulong AssociatedAlpha = 1;

    /// <summary>The ExtraSamples value of unassociated alpha.</summary>
    private const ulong UnassociatedAlpha = 2;

    /// <summary>The Compression value of Group 3, which the Tiff encoders do not write.</summary>
    private const int Undefined = 3;

    /// <summary>A bit depth that is a power of two but too wide to read as an integer.</summary>
    private const uint SixtyFourBits = 64;

    /// <summary>The bit depth of a 32-bit sample.</summary>
    private const uint ThirtyTwoBits = 32;

    /// <summary>The largest image dimension.</summary>
    private const uint LargestDimension = int.MaxValue;

    /// <summary>The edge of a tile.</summary>
    private const uint TileEdge = 16;

    /// <summary>Photometric values that have no JPEG colour.</summary>
    private static readonly ulong[] OtherPhotometrics = [Palette, Mask, Separated, CieLab, ulong.MaxValue];

    /// <summary>Compression values that no reader handles, around each one that is handled.</summary>
    private static readonly ulong[] UnsupportedCompressions = [0, 6, 9, 10, 32_771, 32_772, 32_774, 32_945, 32_947, 49_999, 50_001, ushort.MaxValue];

    /// <summary>The bit depths that have no reader, around each depth that has one.</summary>
    private static readonly uint[] UnreadableDepths = [0, 3, 5, 7, 9, 17, 31, 33, SixtyFourBits];

    /// <summary>Checks that a bad fill order and a short bit-reversed strip are refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BadFillOrderOrShortReversedStrip_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            With(Short(FillOrderTag, BadFillOrder)),
            With(Short(FillOrderTag, LeastSignificantFirst), TiffTestEntry.Long(StripByteCounts, 1)),
            With(Short(Predictor, Differencing), TiffTestEntry.Long(StripByteCounts, 1)),
            With(Short(PlanarConfiguration, SeparatePlanes), TiffTestEntry.Long(StripByteCounts, 1)),
            With(Short(PlanarConfiguration, 1, 1)),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that sample depths without a reader are refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnreadableDepth_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        foreach (var compression in UnsupportedCompressions)
        {
            var file = With(Short(CompressionTag, compression));
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<NotSupportedException>();
        }

        foreach (var depth in UnreadableDepths)
        {
            var file = With(Short(BitsPerSample, depth));
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Checks that dimensions and tables that cannot describe a real page are refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ImpossibleDimensions_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            With(TiffTestEntry.Long(ImageWidth, 0)),
            With(TiffTestEntry.Long(ImageWidth, 0x8000_0000)),
            With(TiffTestEntry.Long(StripByteCounts, StripLength, StripLength)),
            With([TiffTestEntry.Long(ImageWidth, LargestDimension), TiffTestEntry.Long(ImageLength, LargestDimension), .. Tiles(TileEdge, TileEdge)]),
            With([Short(BitsPerSample, ThirtyTwoBits), .. Tiles(HugeTile, TileEdge)]),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that luma and chroma pages with tiles too large for a buffer are refused in both readers.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HugeLumaChromaTiles_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            LumaChromaPage([Short(Subsampling, 1, 1), .. Tiles(HugeTile, HugeTile)]),
            LumaChromaPage([Short(Subsampling, 1, 1), .. Tiles(HugeTile, TileEdge)]),
            LumaChromaPage(Tiles(HugeTile, HugeTile)),
        ];
        foreach (var file in files)
        {
            await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
            await Assert.That(async () => await DecodeStream(file, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that the stream reader refuses ranges outside the stream and fields of the wrong shape.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeStream_RangesAndFieldShapes_ThrowInvalidData(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            With(TiffTestEntry.Long(StripOffsets, FarOffset)),
            With(TiffTestEntry.Long(StripByteCounts, FarOffset)),
            LumaChromaPage(Short(BitsPerSample, EightBits, EightBits)),
            LumaChromaPage(TiffTestEntry.Long(BitsPerSample, EightBits, EightBits, EightBits)),
        ];
        foreach (var file in files)
        {
            await Assert.That(async () => await DecodeStream(file, cancellationToken)).Throws<InvalidDataException>();
        }

        var bilevel = With([Short(BitsPerSample, 1), .. Tiles(HugeTile, HugeTile)]);
        await using var stream = new MemoryStream(bilevel);
        await Assert.That(async () => await TiffStreams.DecodeBilevelAsync(stream, new byte[1], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that planar red, green, blue pages with associated and unassociated alpha decode.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PlanarAlpha_Decodes(CancellationToken cancellationToken)
    {
        foreach (var kind in new[] { AssociatedAlpha, UnassociatedAlpha })
        {
            var file = With(
                Short(Photometric, RedGreenBlue),
                Short(SamplesPerPixel, FourSamples),
                Short(BitsPerSample, EightBits, EightBits, EightBits, EightBits),
                Short(ExtraSamples, kind),
                Short(PlanarConfiguration, SeparatePlanes),
                TiffTestEntry.Long(StripOffsets, TiffTestFile.DataOffset, TiffTestFile.DataOffset, TiffTestFile.DataOffset, TiffTestFile.DataOffset),
                TiffTestEntry.Long(StripByteCounts, StripLength, StripLength, StripLength, StripLength));
            await Assert.That(TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).IsEqualTo(new(Width, 1));
        }
    }

    /// <summary>Checks that a scalar field that does not fit in 32 bits is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ScalarBeyondThirtyTwoBits_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = MakeBig(static entries => entries[PlanarConfiguration] = TiffTestEntry.Long8(PlanarConfiguration, BeyondLong));
        await Assert.That(() => TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that photometric values that have no JPEG colour are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadColor_OtherPhotometric_ThrowsNotSupported()
    {
        foreach (var photometric in OtherPhotometrics)
        {
            await Assert.That(() => TiffJpegLayout.ReadColor(photometric, ThreeSamples)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Checks that the luma and chroma encoder refuses compression it cannot write.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeLumaChroma_UnsupportedCompression_ThrowsArgumentOutOfRange(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        byte[] pixels = [1, 2, ThreeSamples, byte.MaxValue];
        foreach (var compression in new[] { TiffEncodingCompression.PackBits, (TiffEncodingCompression)Undefined })
        {
            var writer = new ArrayBufferWriter<byte>();
            await Assert.That(() => TiffImages.EncodeLumaChroma(pixels, size, writer, TiffChromaSubsampling.HalfBoth, compression, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Checks that a segment that is not sequential JPEG is refused as unsupported.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ProgressiveJpegSegment_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var size = new ImageSize(BlockSide, BlockSide);
        var jpeg = TiffJpegFixtures.Jpeg(size, 1, hasTables: true, neutral: false, redGreenBlueIdentifiers: false);
        jpeg[FindFrame(jpeg) + 1] = (byte)JpegMarker.StartOfFrame2;
        var file = TiffJpegFixtures.Wrap(size, BlockSide, TiffPhotometric.BlackIsZero, false, [jpeg], []);
        await Assert.That(() => TiffImages.Decode(file, 0, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a segment whose component sampling disagrees with the TIFF is refused.</summary>
    /// <param name="component">The component whose sampling is changed.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task Decode_JpegSamplingThatDisagreesWithTheTiff_ThrowsInvalidData(int component, CancellationToken cancellationToken)
    {
        var size = new ImageSize(BlockSide, BlockSide);
        var jpeg = TiffJpegFixtures.Jpeg(size, ThreeSamples, hasTables: true, neutral: false, redGreenBlueIdentifiers: false);
        jpeg[FindFrame(jpeg) + FirstSamplingOffset + (component * ComponentBytes)] = DoubledSampling;
        var file = TiffJpegFixtures.Wrap(size, BlockSide, TiffPhotometric.RedGreenBlue, false, [jpeg], []);
        await Assert.That(() => TiffImages.Decode(file, 0, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an unused strip buffer accepts no bytes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Advance_UnusedBuffer_AcceptsOnlyZero()
    {
        var buffer = default(TiffStripBuffer);
        buffer.Advance(0);
        await Assert.That(static () => default(TiffStripBuffer).Advance(1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(buffer.Length).IsEqualTo(0);
    }

    /// <summary>Finds the start of the frame header of a JPEG stream.</summary>
    /// <param name="jpeg">The JPEG stream.</param>
    /// <returns>The offset of the marker prefix of the frame header.</returns>
    private static int FindFrame(byte[] jpeg) => jpeg.AsSpan().IndexOf([byte.MaxValue, (byte)JpegMarker.StartOfFrame0]);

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

    /// <summary>Makes a luma and chroma page of uncompressed samples with the given extra entries.</summary>
    /// <param name="others">The entries to set.</param>
    /// <returns>The file.</returns>
    private static byte[] LumaChromaPage(params TiffTestEntry[] others) =>
        With([Short(Photometric, LumaChroma), Short(SamplesPerPixel, ThreeSamples), Short(BitsPerSample, EightBits, EightBits, EightBits), .. others]);

    /// <summary>Decodes a page through the stream reader.</summary>
    /// <param name="file">The TIFF file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded pixels.</returns>
    private static async Task<byte[]> DecodeStream(byte[] file, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream(file);
        var output = new byte[OutputBytes];
        _ = await TiffStreams.DecodeAsync(stream, output, cancellationToken);
        return output;
    }

    /// <summary>Makes a directory entry holding shorts.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">The values.</param>
    /// <returns>The entry.</returns>
    private static TiffTestEntry Short(ushort tag, params ulong[] values) => TiffTestEntry.Short(tag, values);
}
