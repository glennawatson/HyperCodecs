// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Fits;

namespace HyperCodecs.Tests;

/// <summary>Checks lossless and quantized HCOMPRESS_1 through the FITS sample APIs.</summary>
public sealed class FitsHCompressImagesTests
{
    /// <summary>The logical width of the independent impulse tile.</summary>
    private const int Width = 7;

    /// <summary>The logical height of the independent impulse tile.</summary>
    private const int Height = 5;

    /// <summary>The starting offset of the first variable-length descriptor.</summary>
    private const int Descriptor = FitsFraming.BlockBytes + FitsFraming.BlockBytes;

    /// <summary>The heap position of the first and only compressed tile.</summary>
    private const int Heap = Descriptor + FitsTileColumn.ShortWidth;

    /// <summary>The magnitude stream of an independent CFITSIO tile with one nonzero spatial sample.</summary>
    private const string ImpulseTile = "DD990000000500000007000000000000000000000000040403F7A01888FFBFEF6FFEFFBFEF6FFEFFBFEF6FDBF6C0F500";

    /// <summary>Recovers the original 7-by-5 sample plane from an independent bitstream.</summary>
    /// <param name="token">Cancels writing and reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadRaw_IndependentOddTile(CancellationToken token)
    {
        const short Impulse = 7;
        var file = WithPayload(Convert.FromHexString(ImpulseTile), token);
        var actual = new short[Width * Height];
        var expected = new short[actual.Length];
        expected[0] = Impulse;
        var information = FitsImages.ReadRaw(file, actual, token);
        await Assert.That(information.Size).IsEqualTo(new(Width, Height));
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();

        var calibrated = new double[expected.Length];
        _ = FitsImages.ReadPhysical(file, calibrated, token);
        await Assert.That(calibrated.AsSpan().SequenceEqual(Array.ConvertAll(expected, static sample => (double)sample))).IsTrue();
    }

    /// <summary>Recovers a single-row or single-column tile with empty transform quadrants.</summary>
    /// <param name="width">The tile width.</param>
    /// <param name="height">The tile height.</param>
    /// <param name="token">Cancels the tile operations.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(1, Width)]
    [Arguments(Width, 1)]
    public async Task Decode_RecoversOneDimensionalTile(int width, int height, CancellationToken token)
    {
        short[] values = [1, short.MinValue, short.MaxValue, -1, 0, short.MinValue, 1];
        var source = MemoryMarshal.AsBytes(values.AsSpan());
        var actual = new byte[source.Length];
        var size = new ImageSize(width, height);
        byte[]? heap = null;
        try
        {
            var length = FitsHCompressTile.Encode(source, size, sizeof(short), 0, ref heap, 0, token);
            FitsHCompressTile.Decode(heap.AsSpan(0, length), actual, size, sizeof(short), true, token);
            await Assert.That(source.SequenceEqual(actual)).IsTrue();
        }
        finally
        {
            if (heap is not null)
            {
                ArrayPool<byte>.Shared.Return(heap);
            }
        }
    }

    /// <summary>Matches independent, non-smoothed HCOMPRESS values at an absolute scale of eleven.</summary>
    /// <param name="fromEncoder">Whether to generate the quantized tile with this encoder.</param>
    /// <param name="token">Cancels writing and reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadRaw_MatchesIndependentQuantizedImage(bool fromEncoder, CancellationToken token)
    {
        const string Compressed = "DD9900000005000000070000000B0000000000000091080807F43DEFEC47DCE81C703EC1044C0F5DF877FF7C341F511E5F941F5801F511FF7A1EA7D4FA01F7E807F01903D04100D04C7BAF72002001C408";
        const string Reconstructed = "0002FFF20024FFD70046FFBD0065FFA50087FF8A00A8FF7000CBFF5700EFFF3D0111FF220133FF080155FEF00174FED50195FEBB01B8FEA001DCFE8701FDFE6C0222FE540243";
        var file = fromEncoder ? EncodeQuantized(token) : WithPayload(Convert.FromHexString(Compressed), token);
        var expected = Convert.FromHexString(Reconstructed);
        var actual = new short[Width * Height];
        _ = FitsImages.ReadRaw(file, actual, token);
        Span<byte> reconstructed = stackalloc byte[Width * Height * sizeof(short)];
        var remaining = reconstructed;
        foreach (var sample in actual)
        {
            BinaryPrimitives.WriteInt16BigEndian(remaining, sample);
            remaining = remaining[sizeof(short)..];
        }

        await Assert.That(reconstructed.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Reconstructs native sample widths and their extrema without overflowing the transform.</summary>
    /// <param name="token">Cancels the image operations.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeTiledSamples_PreservesAllIntegerWidths(CancellationToken token)
    {
        var values = new int[Width * Height];
        values[0] = int.MaxValue;
        values[1] = int.MinValue;
        values[^1] = short.MinValue;
        await Assert.That(RoundTrip(values, new(Width, Height), token)).IsTrue();
        await Assert.That(RoundTrip(Array.ConvertAll(values, static value => (short)value), new(Width, Height), token)).IsTrue();
        await Assert.That(RoundTrip(Array.ConvertAll(values, static value => (byte)value), new(Width, Height), token)).IsTrue();
    }

    /// <summary>Checks malformed dimensions, an invalid mode and a truncated sign stream.</summary>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadRaw_RejectsInvalidHCompressTile(CancellationToken token)
    {
        var payload = Convert.FromHexString(ImpulseTile);
        var invalid = WithPayload(payload.AsSpan(0, payload.Length - 1), token);
        var actual = new short[Width * Height];
        await Assert.That(() => FitsImages.ReadRaw(invalid, actual, token)).Throws<InvalidDataException>();
        invalid = WithPayload(payload, token);
        invalid[Heap + FitsHCompressHeader.Size] = 0x90;
        await Assert.That(() => FitsImages.ReadRaw(invalid, actual, token)).Throws<InvalidDataException>();
        invalid = WithPayload(payload.AsSpan(0, FitsHCompressHeader.Size + 1), token);
        invalid[Heap + FitsHCompressHeader.Size] = 0xFF;
        await Assert.That(() => FitsImages.ReadRaw(invalid, actual, token)).Throws<InvalidDataException>();
        invalid = WithPayload(payload, token);
        invalid[Heap + sizeof(ushort)] = 1;
        await Assert.That(() => FitsImages.ReadRaw(invalid, actual, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects sample representations and tile sizes outside the interoperable writer range.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeTiledSamples_RejectsIncompatibleInput(CancellationToken token)
    {
        var file = new ArrayBufferWriter<byte>();
        var values = new float[Width * Height];
        await Assert.That(() => FitsImages.EncodeTiledSamples(values, [Width, Height], FitsScaling.Identity, FitsTileCompression.HCompress, file, token)).Throws<ArgumentException>();
        await Assert.That(() => FitsImages.EncodeTiledSamples([0], [1], FitsScaling.Identity, FitsTileCompression.HCompress, file, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FitsImages.EncodeHCompressedSamples(new short[Width * Height], [Width, Height], FitsScaling.Identity, new(-1), file, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(file.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Appends an HCOMPRESS extension after the original primary image.</summary>
    /// <param name="token">Cancels writing and reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeHCompressedImageExtension_AppendsLosslessExtension(CancellationToken token)
    {
        var pixels = new short[Width * Height];
        pixels[^1] = short.MinValue;
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples<byte>([1], [1], FitsScaling.Identity, file, token);
        FitsImages.EncodeHCompressedImageExtension(pixels, [Width, Height], FitsScaling.Identity, new(0), file, token);
        var actual = new short[pixels.Length];
        _ = FitsImages.ReadRaw(file.WrittenSpan, actual, new(1, 0), token);
        await Assert.That(actual.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Fuzzes clipped Haar groups and signed coefficients over varied small tile geometries.</summary>
    /// <param name="token">Cancels test operations.</param>
    [Test]
    public void EncodeTiledSamples_FuzzesSizesAndSignedSamples(CancellationToken token)
    {
        const int MaximumDimension = 29;
        const int Cases = 256;
        var extents = Gen.Int[FitsHCompressHeader.MinimumSide, MaximumDimension];
        var sizes = extents.SelectMany(width => extents.Select(height => new ImageSize(width, height)));
        var rasters = sizes.SelectMany(static size => Gen.Int.Array[size.Width * size.Height].Select(values => new Raster(size, values)));
        rasters.Sample(raster => RoundTrip(raster.Values, raster.Size, token), iter: Cases, threads: 1);
    }

    /// <summary>Fuzzes single-byte corruption of a bounded transform and its bitplanes.</summary>
    /// <param name="token">Cancels test operations.</param>
    [Test]
    public void ReadRaw_FuzzesCorruptedBitplanes(CancellationToken token)
    {
        const int Cases = 256;
        var payload = Convert.FromHexString(ImpulseTile);
        Gen.Int[0, payload.Length - 1].SelectMany(offset => Gen.Byte.Select(value => new Mutation(offset, value))).Sample(
            mutation => ReadMutation(payload, mutation, token),
            iter: Cases,
            threads: 1);
    }

    /// <summary>Decodes a mutated tile, allowing only a successful decode or a format error.</summary>
    /// <param name="payload">The independent compressed tile.</param>
    /// <param name="mutation">The byte displacement and replacement.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>Whether the file is contained by the parser's error contract.</returns>
    private static bool ReadMutation(ReadOnlySpan<byte> payload, Mutation mutation, CancellationToken token)
    {
        var file = WithPayload(payload, token);
        file[Heap + mutation.Offset] = mutation.Value;
        try
        {
            _ = FitsImages.ReadRaw(file, new short[Width * Height], token);
        }
        catch (InvalidDataException)
        {
            return true;
        }

        return true;
    }

    /// <summary>Writes a synthetic image and compares the reconstructed native raster.</summary>
    /// <typeparam name="T">The exact integer storage type.</typeparam>
    /// <param name="values">The native source values.</param>
    /// <param name="size">The logical width and height.</param>
    /// <param name="token">Cancels writing and reading.</param>
    /// <returns>Whether the sample values are identical.</returns>
    private static bool RoundTrip<T>(T[] values, ImageSize size, CancellationToken token)
        where T : unmanaged, IEquatable<T>
    {
        var file = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(values, [size.Width, size.Height], FitsScaling.Identity, FitsTileCompression.HCompress, file, token);
        var actual = new T[values.Length];
        _ = FitsImages.ReadRaw(file.WrittenSpan, actual, token);
        return actual.AsSpan().SequenceEqual(values);
    }

    /// <summary>Installs an independent compressed payload in a single-tile FITS table.</summary>
    /// <param name="payload">The bytes to copy into the heap.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The complete file including padded header and data blocks.</returns>
    private static byte[] WithPayload(ReadOnlySpan<byte> payload, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(new short[Width * Height], [Width, Height], FitsScaling.Identity, FitsTileCompression.HCompress, writer, token);
        var file = writer.WrittenSpan.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(Descriptor), payload.Length);
        payload.CopyTo(file.AsSpan(Heap));
        var cardName = "PCOUNT  = "u8;
        var offset = file.AsSpan().IndexOf(cardName);
        var field = file.AsSpan(offset + cardName.Length, FitsFraming.CardBytes - cardName.Length);
        field.Fill(FitsFraming.Space);
        _ = Utf8Formatter.TryFormat(payload.Length, field, out _);
        return file;
    }

    /// <summary>Encodes the synthetic sequence used by the independent quantized tile.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The complete FITS file.</returns>
    private static byte[] EncodeQuantized(CancellationToken token)
    {
        const int Rising = 17;
        const int Falling = -13;
        const int Scale = 11;
        var samples = Enumerable.Range(0, Width * Height).Select(static index => (short)((index & 1) == 0 ? index * Rising : index * Falling)).ToArray();
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeHCompressedSamples(samples, [Width, Height], FitsScaling.Identity, new(Scale), writer, token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>A replacement byte in a synthetic tile.</summary>
    /// <param name="Offset">The offset into the tile payload.</param>
    /// <param name="Value">The replacement byte.</param>
    private readonly record struct Mutation(int Offset, byte Value);

    /// <summary>A generated integer image.</summary>
    /// <param name="Size">The logical image size.</param>
    /// <param name="Values">The native samples.</param>
    private sealed record Raster(ImageSize Size, int[] Values);
}
