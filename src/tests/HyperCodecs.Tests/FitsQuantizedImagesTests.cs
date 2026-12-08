// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Numerics;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Fits;

namespace HyperCodecs.Tests;

/// <summary>Checks the floating-point FITS tile metadata, reconstruction and fallback.</summary>
public sealed class FitsQuantizedImagesTests
{
    /// <summary>The number of pixels along the first axis.</summary>
    private const int Width = 53;

    /// <summary>The number of rows in a test plane.</summary>
    private const int Height = 37;

    /// <summary>The chosen quantized tile spacing.</summary>
    private const double Step = 0.25;

    /// <summary>The largest allowed error accounting for output rounding.</summary>
    private const double Tolerance = 0.12501;

    /// <summary>The first row for an image following an empty primary header.</summary>
    private const int Table = FitsFraming.BlockBytes + FitsFraming.BlockBytes;

    /// <summary>The first scale double, after two P descriptors.</summary>
    private const int Scale = Table + FitsTileColumn.ShortWidth + FitsTileColumn.ShortWidth;

    /// <summary>The first plane contains a quantized tile; the next plane requires lossless gzip.</summary>
    /// <param name="compression">The codec used for the stored integers.</param>
    /// <param name="seed">The dither seed, or zero for undithered grids.</param>
    /// <param name="preserveZero">Whether exact zero bypasses dithering.</param>
    /// <param name="token">Cancels writing and reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(FitsTileCompression.Rice, 0, false)]
    [Arguments(FitsTileCompression.Gzip, 17, false)]
    [Arguments(FitsTileCompression.ShuffledGzip, FitsDither.Length, true)]
    [Arguments(FitsTileCompression.HCompress, 1, true)]
    public async Task EncodeQuantizedSamples_UsesNativeAndFallbackTiles(FitsTileCompression compression, int seed, bool preserveZero, CancellationToken token)
    {
        var first = Create<float>();
        var second = first.ToArray();
        second[0] = float.PositiveInfinity;
        second[1] = -0F;
        float[] planes = [.. first, .. second];
        const int Planes = 2;
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeQuantizedSamples(planes, [Width, Height, Planes], FitsScaling.Identity, compression, new(Step, seed, preserveZero), file, token);
        var packed = file.WrittenMemory;
        var native = new float[first.Length];
        var information = FitsImages.ReadRaw(packed.Span, native, token);
        await Assert.That(information.PlaneCount).IsEqualTo(Planes);
        await Assert.That(WithinStep(first, native, preserveZero)).IsTrue();
        await Assert.That(BinaryPrimitives.ReadInt32BigEndian(packed.Span[Table..]) > 0).IsTrue();
        await Assert.That(BinaryPrimitives.ReadInt32BigEndian(packed.Span[(Table + FitsTileWriteInformation.QuantizedRowBytes)..])).IsEqualTo(0);

        _ = FitsImages.ReadRaw(packed.Span, native, new(1, 1), token);
        await Assert.That(MemoryMarshal.AsBytes(native.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(second.AsSpan()))).IsTrue();
    }

    /// <summary>Combines calibrated floating-point pixels with a separately declared FITS scale and zero point.</summary>
    /// <param name="token">Cancels writing and reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeQuantizedImageExtension_AppliesCalibrationAfterQuantization(CancellationToken token)
    {
        const double Gain = 2;
        const double Zero = 13;
        var samples = Create<double>();
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples<byte>([1], [1], FitsScaling.Identity, file, token);
        FitsImages.EncodeQuantizedImageExtension(samples, [Width, Height], new(Gain, Zero, null), FitsTileCompression.ShuffledGzip, new(Step, 1, true), file, token);
        var physical = new double[samples.Length];
        var raw = new double[samples.Length];
        _ = FitsImages.ReadPhysical(file.WrittenSpan, physical, new(1, 0), token);
        _ = FitsImages.ReadRaw(file.WrittenSpan, raw, new(1, 0), token);
        for (var index = 0; index < raw.Length; index++)
        {
            raw[index] = (raw[index] * Gain) + Zero;
        }

        await Assert.That(raw.AsSpan().SequenceEqual(physical)).IsTrue();
    }

    /// <summary>Rejects scale fields and seeds that cannot describe the compressed words.</summary>
    /// <param name="token">Cancels the image operations.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadRaw_RejectsInvalidQuantizationMetadata(CancellationToken token)
    {
        var file = new ArrayBufferWriter<byte>();
        var source = Create<double>();
        FitsImages.EncodeQuantizedSamples(source, [Width, Height], FitsScaling.Identity, FitsTileCompression.Rice, new(Step, 1, false), file, token);
        var invalid = file.WrittenSpan.ToArray();
        BinaryPrimitives.WriteDoubleBigEndian(invalid.AsSpan(Scale), double.NaN);
        var output = new double[source.Length];
        await Assert.That(() => FitsImages.ReadRaw(invalid, output, token)).Throws<InvalidDataException>();

        invalid = file.WrittenSpan.ToArray();
        var keyword = invalid.AsSpan().IndexOf("ZDITHER0"u8);
        invalid[keyword] = (byte)'C';
        await Assert.That(() => FitsImages.ReadRaw(invalid, output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Uses undithered restoration when a legacy table has a scale and zero but no ZQUANTIZ keyword.</summary>
    /// <param name="token">Cancels the image operations.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadRaw_UsesLegacyLinearGridWithoutQuantizationKeyword(CancellationToken token)
    {
        var file = new ArrayBufferWriter<byte>();
        var source = Create<double>();
        FitsImages.EncodeQuantizedSamples(source, [Width, Height], FitsScaling.Identity, FitsTileCompression.Rice, new(Step, 0, false), file, token);
        var bytes = file.WrittenSpan.ToArray();
        bytes[bytes.AsSpan().IndexOf("ZQUANTIZ"u8)] = (byte)'C';
        var output = new double[source.Length];
        _ = FitsImages.ReadRaw(bytes, output, token);
        await Assert.That(WithinStep(source, output, false)).IsTrue();
    }

    /// <summary>Matches known Park-Miller values and distinguishes the standard and CFITSIO exact-zero codes.</summary>
    /// <param name="compatible">Whether the table has CFITSIO's default extension name and no blank keyword.</param>
    /// <param name="token">Cancels the test operations.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadRaw_AppliesPrescribedDitherAndZeroCodes(bool compatible, CancellationToken token)
    {
        const int StandardZero = -2_147_483_647;
        const int CfitsioZero = -2_147_483_646;
        const int ThirdRandomSeed = 1_622_650_073;
        const int FourthRandomSeed = 984_943_658;
        const int Positive = 12;
        const double HalfStep = 0.5;
        int[] words = [compatible ? CfitsioZero : StandardZero, int.MinValue, CfitsioZero, Positive];
        var file = DirectTile(words, compatible, token);
        var actual = new double[words.Length];
        _ = FitsImages.ReadRaw(file, actual, token);
        await Assert.That(actual[0]).IsEqualTo(0);
        if (!compatible)
        {
            await Assert.That(double.IsNaN(actual[1])).IsTrue();
        }

        const int Third = 2;
        var third = compatible ? 0 : (CfitsioZero - (double)(float)(ThirdRandomSeed / (double)int.MaxValue) + HalfStep) * Step;
        const double Fourth = (Positive - (double)(float)(FourthRandomSeed / (double)int.MaxValue) + HalfStep) * Step;
        await Assert.That(actual[Third]).IsEqualTo(third);
        await Assert.That(actual[^1]).IsEqualTo(Fourth);
    }

    /// <summary>Uses a per-row blank column instead of the image's ZBLANK keyword.</summary>
    /// <param name="type">The fixed-width integer type of the blank column.</param>
    /// <param name="token">Cancels the test operations.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments('B')]
    [Arguments('I')]
    [Arguments('J')]
    [Arguments('K')]
    public async Task ReadRaw_UsesTheRowBlankMarker(char type, CancellationToken token)
    {
        const byte RowBlank = 7;
        int[] words = [RowBlank, int.MinValue, 0, 1];
        var file = DirectTile(words, false, token);
        AddBlankColumn(file, (byte)type, RowBlank);
        var actual = new double[words.Length];
        _ = FitsImages.ReadRaw(file, actual, token);
        await Assert.That(double.IsNaN(actual[0])).IsTrue();
        await Assert.That(double.IsFinite(actual[1])).IsTrue();
    }

    /// <summary>Checks the final value of the prescribed table and the next starting offset.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Advance_DitherTable_RestartsAtNextOffset()
    {
        const int FinalParkMillerSeed = 1_043_618_065;
        const int NextIndex = 65;
        var first = FitsDither.Start(0, 1);
        var last = first.Remaining[^1];
        var next = first.Advance(first.Remaining.Length);
        await Assert.That(last).IsEqualTo((float)(FinalParkMillerSeed / (double)int.MaxValue));
        await Assert.That(next.Offset).IsEqualTo(1);
        await Assert.That(next.Index).IsEqualTo(NextIndex);
    }

    /// <summary>Fuzzes dither offsets and signed values through multiple blocks of the integer codec.</summary>
    /// <param name="token">Cancels all image processing.</param>
    [Test]
    public void EncodeQuantizedSamples_FuzzesDitheredValues(CancellationToken token)
    {
        const int Length = 145;
        const int Range = 2048;
        const int Cases = 96;
        Gen.Int[1, FitsDither.Length]
            .SelectMany(static seed => Gen.Int[-Range, Range].Array[Length].Select(values => new SampleSet(seed, values)))
            .Sample(sample => RoundTrip(sample, token), iter: Cases, threads: 1);
    }

    /// <summary>Quantizes samples over both positive and negative sides of their grid.</summary>
    /// <param name="sample">The generated seed and samples.</param>
    /// <param name="token">Cancels encoding or decoding.</param>
    /// <returns>True if each result is within half a step of its input.</returns>
    private static bool RoundTrip(SampleSet sample, CancellationToken token)
    {
        const float Unit = 0.021F;
        var source = Array.ConvertAll(sample.Values, static value => value * Unit);
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeQuantizedSamples(source, [source.Length], FitsScaling.Identity, FitsTileCompression.Rice, new(Step, sample.Seed, false), file, token);
        var actual = new float[source.Length];
        _ = FitsImages.ReadRaw(file.WrittenSpan, actual, token);
        return WithinStep(source, actual, false);
    }

    /// <summary>Creates a FITS table around literal quantized words without using the floating-point quantizer.</summary>
    /// <param name="words">The literal integer samples.</param>
    /// <param name="compatible">Whether to declare the legacy zero layout instead of a blank value.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The complete single-tile file.</returns>
    private static byte[] DirectTile(int[] words, bool compatible, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeQuantizedSamples(new double[words.Length], [words.Length], FitsScaling.Identity, FitsTileCompression.Rice, new(Step, 1, true), writer, token);
        var file = writer.WrittenSpan.ToArray();
        var raw = MemoryMarshal.AsBytes(words.AsSpan());
        var length = FitsRiceEncoder.Encode(raw, file.AsSpan(Table + FitsTileWriteInformation.QuantizedRowBytes), sizeof(int), token);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(Table), length);
        WriteIntegerCard(file.AsSpan(), "PCOUNT  "u8, length);
        if (compatible)
        {
            var card = file.AsSpan(file.AsSpan().IndexOf("ZBLANK  "u8), FitsFraming.CardBytes);
            card.Fill(FitsFraming.Space);
            "EXTNAME = 'COMPRESSED_IMAGE'"u8.CopyTo(card);
        }
        else
        {
            WriteIntegerCard(file.AsSpan(), "ZBLANK  "u8, int.MinValue);
        }

        return file;
    }

    /// <summary>Adds a scalar blank field before the synthetic file's heap.</summary>
    /// <param name="file">The complete single-tile file.</param>
    /// <param name="type">The storage type of the fixed column.</param>
    /// <param name="marker">The tile's blank value.</param>
    private static void AddBlankColumn(Span<byte> file, byte type, byte marker)
    {
        const int FieldCount = 5;
        const int TypeOffset = FitsFraming.KeywordBytes + 3;
        var width = FitsTileColumn.UnitBytes(type);
        WriteIntegerCard(file, "NAXIS1  "u8, FitsTileWriteInformation.QuantizedRowBytes + width);
        WriteIntegerCard(file, "TFIELDS "u8, FieldCount);

        var end = FitsFraming.BlockBytes + file[FitsFraming.BlockBytes..Table].IndexOf("END     "u8);
        var names = file[end..];
        names[..FitsFraming.CardBytes].Fill(FitsFraming.Space);
        "TTYPE5  = 'ZBLANK'"u8.CopyTo(names);
        names = names[FitsFraming.CardBytes..];
        "TFORM5  = 'J'"u8.CopyTo(names);
        names[TypeOffset] = type;
        "END"u8.CopyTo(names[FitsFraming.CardBytes..]);

        var heap = file[(Table + FitsTileWriteInformation.QuantizedRowBytes)..];
        var length = BinaryPrimitives.ReadInt32BigEndian(file[Table..]);
        heap[..length].CopyTo(heap[width..]);
        heap[..width].Clear();
        heap[width - 1] = marker;
    }

    /// <summary>Replaces an existing integer keyword in a test FITS table.</summary>
    /// <param name="file">The complete FITS file.</param>
    /// <param name="name">The exact padded keyword.</param>
    /// <param name="value">Its replacement numeric field.</param>
    private static void WriteIntegerCard(Span<byte> file, ReadOnlySpan<byte> name, int value)
    {
        const int FieldOffset = FitsFraming.KeywordBytes + sizeof(ushort);
        var field = file.Slice(file.IndexOf(name) + FieldOffset, FitsFraming.CardBytes - FieldOffset);
        field.Fill(FitsFraming.Space);
        _ = Utf8Formatter.TryFormat(value, field, out _);
    }

    /// <summary>Creates a varied array containing zeros and an undefined pixel.</summary>
    /// <typeparam name="T">The floating-point type to exercise.</typeparam>
    /// <returns>The native sample plane.</returns>
    private static T[] Create<T>()
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        const double Rate = 0.043;
        const double Amplitude = 75;
        var source = new T[Width * Height];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = T.CreateTruncating(Math.Sin(index * Rate) * Amplitude);
        }

        source[1] = T.NaN;
        return source;
    }

    /// <summary>Checks the half-step error bound and the undefined and exact-zero conventions.</summary>
    /// <typeparam name="T">The native floating-point type.</typeparam>
    /// <param name="source">The original values.</param>
    /// <param name="decoded">The reconstructed values.</param>
    /// <param name="preserveZero">Whether exact zero must be preserved.</param>
    /// <returns>Whether all reconstruction errors are acceptable.</returns>
    private static bool WithinStep<T>(T[] source, T[] decoded, bool preserveZero)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        for (var index = 0; index < source.Length; index++)
        {
            var expected = source[index];
            var actual = decoded[index];
            if (!expected.Equals(actual) && ((preserveZero && T.IsZero(expected)) || !(double.CreateTruncating(T.Abs(expected - actual)) <= Tolerance)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A generated sample series and its exact sequence seed.</summary>
    /// <param name="Seed">The seed in the standard random table.</param>
    /// <param name="Values">The signed values to transform to floating point.</param>
    private sealed record SampleSet(int Seed, int[] Values);
}
