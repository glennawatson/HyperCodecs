// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks FITS storage, calibration, framing, and previews against independent bytes.</summary>
public sealed class FitsImagesTests
{
    /// <summary>The independently constructed fixture's square dimensions.</summary>
    private const int FixtureSide = 2;

    /// <summary>The FITS card for unsigned byte samples.</summary>
    private const string ByteSamples = "BITPIX  =                    8";

    /// <summary>The FITS extension card with no parameters.</summary>
    private const string NoParameters = "PCOUNT  =                    0";

    /// <summary>The FITS extension card for one group.</summary>
    private const string OneGroup = "GCOUNT  =                    1";

    /// <summary>Checks physical calibration for all six native sample representations.</summary>
    /// <param name="cancellationToken">Cancels writing and reading.</param>
    /// <returns>A task that checks the same physical output for every representation.</returns>
    [Test]
    public async Task ReadPhysical_AllNativeWidthsApplyCalibration(CancellationToken cancellationToken)
    {
        await AssertCalibratedAsync((byte)0, (byte)1, cancellationToken);
        await AssertCalibratedAsync((short)0, (short)1, cancellationToken);
        await AssertCalibratedAsync(0, 1, cancellationToken);
        await AssertCalibratedAsync(0L, 1L, cancellationToken);
        await AssertCalibratedAsync(0F, 1F, cancellationToken);
        await AssertCalibratedAsync(0D, 1D, cancellationToken);
    }

    /// <summary>Reads a byte array with no row flip or data-dependent preview contrast.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_BytePrimary_PreservesDisplayBytes(CancellationToken cancellationToken)
    {
        var file = FitsTestFiles.ByteImage();
        var size = new ImageSize(FixtureSide, FixtureSide);
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount + 1];
        redGreenBlueAlpha[^1] = byte.MaxValue;
        byte[] expected =
        [
            0, 0, 0, 0xFF, 0x40, 0x40, 0x40, 0xFF,
            0x80, 0x80, 0x80, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        ];

        await Assert.That(FitsImages.Matches(file)).IsTrue();
        await Assert.That(FitsImages.GetSize(file, cancellationToken)).IsEqualTo(size);
        await Assert.That(FitsImages.Decode(file, redGreenBlueAlpha, cancellationToken)).IsEqualTo(size);
        await Assert.That(redGreenBlueAlpha.AsSpan(0, size.RedGreenBlueAlphaByteCount).SequenceEqual(expected)).IsTrue();
        await Assert.That(redGreenBlueAlpha[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Reads exact signed integers, calibrated numbers and the transparent null projection.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadPhysical_SignedArray_AppliesScaleAndBlank(CancellationToken cancellationToken)
    {
        const int Pixels = FixtureSide * FixtureSide;
        const int ThirdSample = 2;
        const int LastSample = 3;
        const double Black = -0.5;
        const double White = 7.5;
        const double Intermediate = 5.5;
        const double Scale = 2;
        const double Zero = 1.5;
        var source = FitsTestFiles.CalibratedImage();
        var size = new ImageSize(FixtureSide, FixtureSide);
        var raw = new short[Pixels];
        var physical = new double[Pixels];
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        short[] expectedRaw = [-1, 2, short.MinValue, 3];
        byte[] expectedRedGreenBlueAlpha =
        [
            0, 0, 0, 0xFF, 0xBF, 0xBF, 0xBF, 0xFF,
            0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF,
        ];

        var rawInformation = FitsImages.ReadRaw(source, raw, cancellationToken);
        var physicalInformation = FitsImages.ReadPhysical(source, physical, cancellationToken);
        await Assert.That(rawInformation).IsEqualTo(physicalInformation);
        await Assert.That(rawInformation.SampleType).IsEqualTo(FitsSampleType.Int16);
        await Assert.That(rawInformation.Scaling).IsEqualTo(new(Scale, Zero, short.MinValue));
        await Assert.That(raw.AsSpan().SequenceEqual(expectedRaw)).IsTrue();
        await Assert.That(physical[0]).IsEqualTo(Black);
        await Assert.That(physical[1]).IsEqualTo(Intermediate);
        await Assert.That(double.IsNaN(physical[ThirdSample])).IsTrue();
        await Assert.That(physical[LastSample]).IsEqualTo(White);
        await Assert.That(FitsImages.Decode(source, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(pixels.AsSpan().SequenceEqual(expectedRedGreenBlueAlpha)).IsTrue();
        await Assert.That(FitsImages.Decode(source, pixels, new(0, 0), new(Black, White), cancellationToken)).IsEqualTo(size);
        await Assert.That(pixels.AsSpan().SequenceEqual(expectedRedGreenBlueAlpha)).IsTrue();
    }

    /// <summary>Walks past an empty primary and binary table to read either plane of a FITS image extension.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task GetInformation_TableBeforeImage_SelectsTheCorrectPlane(CancellationToken cancellationToken)
    {
        const int ImageHeaderDataUnit = 2;
        byte[] file =
        [
            ..FitsTestFiles.HeaderDataUnit([], ["SIMPLE  =                    T", ByteSamples, "NAXIS   =                    0", "EXTEND  =                    T"]),
            ..FitsTestFiles.HeaderDataUnit(
                [0x10, 0x11, 0x12, 0x13],
                [
                "XTENSION= 'BINTABLE'",
                ByteSamples,
                "NAXIS   =                    2",
                "NAXIS1  =                    4",
                "NAXIS2  =                    1",
                NoParameters,
                OneGroup,
                "TFIELDS =                    1",
                "TFORM1  = '1J      '",
            ]),
            ..FitsTestFiles.HeaderDataUnit(
                [0x01, 0x02, 0x03, 0x04],
                [
                "XTENSION= 'IMAGE   '",
                ByteSamples,
                "NAXIS   =                    3",
                "NAXIS1  =                    2",
                "NAXIS2  =                    1",
                "NAXIS3  =                    2",
                NoParameters,
                OneGroup,
            ]),
        ];

        var information = FitsImages.GetInformation(file, cancellationToken);
        var samples = new byte[FixtureSide];
        var selected = FitsImages.ReadRaw(file, samples, new(ImageHeaderDataUnit, 1), cancellationToken);
        await Assert.That(information.HeaderDataUnitIndex).IsEqualTo(ImageHeaderDataUnit);
        await Assert.That(information.PlaneCount).IsEqualTo(FixtureSide);
        await Assert.That(information).IsEqualTo(selected);
        byte[] expectedSamples = [0x03, 0x04];
        await Assert.That(samples.AsSpan().SequenceEqual(expectedSamples)).IsTrue();
        await Assert.That(() => FitsImages.GetInformation(file, new(ImageHeaderDataUnit, FixtureSide), cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FitsImages.GetInformation(file, new(1, 0), cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Writes fixed card fields, big-endian data, and exact header and raster padding.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Encode_GrayImage_MatchesIndependentlyWrittenFile(CancellationToken cancellationToken)
    {
        byte[] redGreenBlueAlpha =
        [
            0, 0, 0, 0xFF, 0x40, 0x40, 0x40, 0xFF,
            0x80, 0x80, 0x80, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
        ];

        var writer = new ArrayBufferWriter<byte>();
        FitsImages.Encode(redGreenBlueAlpha, new(FixtureSide, FixtureSide), writer, cancellationToken);
        await Assert.That(writer.WrittenSpan.SequenceEqual(FitsTestFiles.ByteImage())).IsTrue();
    }

    /// <summary>Preserves every supported native storage width, including floating-point payload bits.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task EncodeSamples_NativeTypes_PreservesExactBigEndianBits(CancellationToken cancellationToken)
    {
        const int SingleNaNPayload = 0x7FC00421;
        const long DoubleNaNPayload = 0x7FF8000000000042;
        await CheckBitsAsync<byte>([0xFF], [0xFF], cancellationToken);
        await CheckBitsAsync([short.MinValue], [0x80, 0x00], cancellationToken);
        await CheckBitsAsync([int.MinValue], [0x80, 0, 0, 0], cancellationToken);
        await CheckBitsAsync([long.MinValue], [0x80, 0, 0, 0, 0, 0, 0, 0], cancellationToken);
        await CheckBitsAsync([BitConverter.Int32BitsToSingle(SingleNaNPayload)], [0x7F, 0xC0, 0x04, 0x21], cancellationToken);
        await CheckBitsAsync([BitConverter.Int64BitsToDouble(DoubleNaNPayload)], [0x7F, 0xF8, 0, 0, 0, 0, 0, 0x42], cancellationToken);
    }

    /// <summary>Appends an IMAGE data unit and starts its data at the next logical block.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task EncodeImageExtension_EmptyPrimary_WritesCompleteImageHeaderDataUnit(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples<byte>([], [], FitsScaling.Identity, writer, cancellationToken);
        FitsImages.EncodeImageExtension([-1], [1], FitsScaling.Identity, writer, cancellationToken);
        byte[] expected =
        [
            ..FitsTestFiles.HeaderDataUnit([], ["SIMPLE  =                    T", ByteSamples, "NAXIS   =                    0", "EXTEND  =                    T"]),
            ..FitsTestFiles.HeaderDataUnit(
                [0xFF, 0xFF, 0xFF, 0xFF],
                [
                "XTENSION= 'IMAGE   '",
                "BITPIX  =                   32",
                "NAXIS   =                    1",
                "NAXIS1  =                    1",
                NoParameters,
                OneGroup,
            ]),
        ];

        await Assert.That(writer.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects colored or transparent pixels before writing any FITS bytes.</summary>
    /// <param name="redGreenBlueAlpha">The packed pixel that cannot round trip.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0x010100FFU)]
    [Arguments(0x0101017FU)]
    public async Task Encode_PixelCannotRoundTrip_LeavesOutputUntouched(uint redGreenBlueAlpha, CancellationToken cancellationToken)
    {
        var raster = new byte[sizeof(uint)];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(raster, redGreenBlueAlpha);
        var writer = new ArrayBufferWriter<byte>();

        await Assert.That(() => FitsImages.Encode(raster, new(1, 1), writer, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects invalid input lengths, mismatched sample types and cancellation.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_IncompleteDataOrSmallOutput_RejectsBeforeRendering(CancellationToken cancellationToken)
    {
        var source = FitsTestFiles.ByteImage();
        var cancelled = new CancellationToken(true);
        await Assert.That(() => FitsImages.GetSize(source.AsSpan(0, source.Length - 1), cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => FitsImages.Decode(source, [], cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FitsImages.ReadRaw(source, new short[1], cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => FitsImages.GetSize(source, cancelled)).Throws<OperationCanceledException>();
    }

    /// <summary>Finds raster data after a header large enough to occupy several logical records.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task EncodeSamples_HeaderSpansBlocks_PreservesTheFirstStoredSample(CancellationToken cancellationToken)
    {
        const int AxisCount = 91;
        const byte Sample = 0x63;
        var axes = new int[AxisCount];
        axes.AsSpan().Fill(1);
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples([Sample], axes, FitsScaling.Identity, writer, cancellationToken);
        var decoded = new byte[1];
        var information = FitsImages.ReadRaw(writer.WrittenSpan, decoded, cancellationToken);
        await Assert.That(writer.WrittenSpan[^FitsTestFiles.Block]).IsEqualTo(Sample);
        await Assert.That(information.PlaneCount).IsEqualTo(1);
        await Assert.That(decoded[0]).IsEqualTo(Sample);
    }

    /// <summary>Clamps infinities and NaNs to transparent while mapping the entire finite display range.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_ExtremeFloatingPointValues_ProjectsOnlyFiniteSamples(CancellationToken cancellationToken)
    {
        double[] samples = [-double.MaxValue, 0, double.MaxValue, double.NaN, double.PositiveInfinity];
        var writer = new ArrayBufferWriter<byte>();
        var output = new byte[samples.Length * ImageSize.PixelBytes];
        FitsImages.EncodeSamples(samples, [samples.Length], FitsScaling.Identity, writer, cancellationToken);
        _ = FitsImages.Decode(writer.WrittenSpan, output, cancellationToken);
        byte[] expected =
        [
            0, 0, 0, 0xFF, 0x80, 0x80, 0x80, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
            0, 0, 0, 0, 0, 0, 0, 0,
        ];

        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks a calibrated pair without converting the source representation.</summary>
    /// <typeparam name="T">The FITS sample representation.</typeparam>
    /// <param name="zero">The zero sample in its native type.</param>
    /// <param name="one">The one sample in its native type.</param>
    /// <param name="cancellationToken">Cancels writing and reading.</param>
    /// <returns>A task that checks both calibrated values.</returns>
    private static async Task AssertCalibratedAsync<T>(T zero, T one, CancellationToken cancellationToken)
        where T : unmanaged
    {
        const int Width = 2;
        const double Scale = 2;
        T[] samples = [zero, one];
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples(samples, [Width, 1], new(Scale, -1, null), writer, cancellationToken);
        var physical = new double[Width];
        await Assert.That(FitsImages.ReadPhysical(writer.WrittenSpan, physical, cancellationToken).Size).IsEqualTo(new(Width, 1));
        await Assert.That(physical[0]).IsEqualTo(-1D);
        await Assert.That(physical[1]).IsEqualTo(1D);
    }

    /// <summary>Checks independent expected file bits and round-trip native bits for one storage type.</summary>
    /// <typeparam name="T">The storage type.</typeparam>
    /// <param name="samples">The native input samples.</param>
    /// <param name="data">The known FITS bytes.</param>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the test.</returns>
    private static async Task CheckBitsAsync<T>(T[] samples, byte[] data, CancellationToken cancellationToken)
        where T : unmanaged
    {
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples(samples, [samples.Length], FitsScaling.Identity, writer, cancellationToken);
        var decoded = new T[samples.Length];
        _ = FitsImages.ReadRaw(writer.WrittenSpan, decoded, cancellationToken);
        await Assert.That(writer.WrittenSpan.Slice(FitsTestFiles.Block, data.Length).SequenceEqual(data)).IsTrue();
        await Assert.That(MemoryMarshal.AsBytes(samples.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(decoded.AsSpan()))).IsTrue();
    }
}
