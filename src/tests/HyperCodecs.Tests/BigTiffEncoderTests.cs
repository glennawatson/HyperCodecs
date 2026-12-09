// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks the BigTIFF wire layout, alignment, stream behavior and lossless RGBA8 roundtrips.</summary>
public sealed class BigTiffEncoderTests
{
    /// <summary>Checks every encoded byte, including the eight-byte inline BitsPerSample and RATIONAL values.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OnePixel_WritesExactBigTiffDirectory(CancellationToken cancellationToken)
    {
        const string Expected = "49492B00080000001000000000000000"
            + "0E00000000000000"
            + "0001040001000000000000000100000000000000"
            + "0101040001000000000000000100000000000000"
            + "0201030004000000000000000800080008000800"
            + "0301030001000000000000000100000000000000"
            + "0601030001000000000000000200000000000000"
            + "1101100001000000000000003801000000000000"
            + "1501030001000000000000000400000000000000"
            + "1601040001000000000000000100000000000000"
            + "1701100001000000000000000400000000000000"
            + "1A01050001000000000000000100000001000000"
            + "1B01050001000000000000000100000001000000"
            + "1C01030001000000000000000100000000000000"
            + "2801030001000000000000000100000000000000"
            + "5201030001000000000000000200000000000000"
            + "0000000000000000"
            + "11223340";
        var encoded = new ArrayBufferWriter<byte>();
        BigTiffEncoder.Encode([0x11, 0x22, 0x33, 0x40], new(1, 1), encoded, cancellationToken);
        await Assert.That(Convert.ToHexString(encoded.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks that strip offsets include zero padding without adding it to the strip byte count.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OddWidthStrips_WritesAlignedOffsets(CancellationToken cancellationToken)
    {
        const int Width = 2_051;
        const int Height = 2;
        const int TableOffset = 312;
        const int PaddingOffset = 8_548;
        const int TotalBytes = 16_756;
        const byte Sample = 0xA5;
        const string Tables = "580100000000000068210000000000000C200000000000000C20000000000000";
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(Sample);
        var encoded = new ArrayBufferWriter<byte>(TotalBytes);
        encoded.GetSpan(TotalBytes).Fill(byte.MaxValue);
        BigTiffEncoder.Encode(pixels, size, encoded, cancellationToken);
        await Assert.That(encoded.WrittenCount).IsEqualTo(TotalBytes);
        await Assert.That(Convert.ToHexString(encoded.WrittenSpan.Slice(TableOffset, Tables.Length / sizeof(ushort)))).IsEqualTo(Tables);
        await Assert.That(Convert.ToHexString(encoded.WrittenSpan.Slice(PaddingOffset, sizeof(uint)))).IsEqualTo("00000000");
        await AssertDecodedAsync(encoded.WrittenMemory, new(size, pixels), cancellationToken);
    }

    /// <summary>Checks that Zstandard strips use aligned offsets and preserve every red-green-blue-alpha byte.</summary>
    /// <param name="height">The raster height, spanning one or several strips.</param>
    /// <param name="stripCount">The expected number of strips.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>The directory, memory reader and seekable reader checks.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(35, 3)]
    public async Task EncodeZstandard_WritesAlignedStrips(int height, int stripCount, CancellationToken cancellationToken)
    {
        const int Width = 513;
        const int Seed = 39;
        var size = new ImageSize(Width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(pixels);
        var encoded = new ArrayBufferWriter<byte>();
        BigTiffEncoder.EncodeZstandard(pixels, size, encoded, cancellationToken);
        var directory = TiffDirectoryReader.ReadPage(encoded.WrittenSpan, 0, cancellationToken);
        var fields = new TiffPageFields(encoded.WrittenSpan, directory, cancellationToken);
        var offsets = fields.Integers(TiffTag.StripOffsets);
        var actualCount = offsets.Count;
        var aligned = true;
        for (var index = 0; index < actualCount; index++)
        {
            aligned &= offsets.Get(index) % sizeof(ulong) == 0;
        }

        await Assert.That(actualCount).IsEqualTo(stripCount);
        await Assert.That(aligned).IsTrue();
        await AssertDecodedAsync(encoded.WrittenMemory, new(size, pixels), cancellationToken);
        await using var stream = new MemoryStream(encoded.WrittenSpan.ToArray(), writable: false);
        var reconstructed = new byte[pixels.Length];
        await Assert.That(await TiffStreams.DecodeAsync(stream, reconstructed, cancellationToken)).IsEqualTo(size);
        await Assert.That(reconstructed.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks that streaming writes offsets above 4 GiB before asking for the raster.</summary>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeAsync_OffsetAboveFourGiB_PreservesHighWord(CancellationToken cancellationToken)
    {
        const int Width = 65_537;
        const int Height = 16_385;
        const int LastOffsetSlot = 131_384;
        const long FirstStrip = 262_472;
        await using var output = new MemoryStream();
        await Assert.That(async () => await BigTiffEncoder.EncodeAsync(
            Stream.Null,
            new(Width, Height),
            output,
            cancellationToken)).Throws<EndOfStreamException>();
        await Assert.That(output.Length).IsEqualTo(FirstStrip);
        await Assert.That(Convert.ToHexString(output.GetBuffer().AsSpan(LastOffsetSlot, sizeof(ulong)))).IsEqualTo("4801060001000000");
    }

    /// <summary>Checks that the streaming writer does not seek its packed input and produces the same strips.</summary>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeAsync_SequentialInput_MatchesBufferEncoding(CancellationToken cancellationToken)
    {
        const int Width = 2_049;
        const int Height = 2;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels[^1] = byte.MaxValue;
        var expected = new ArrayBufferWriter<byte>();
        BigTiffEncoder.Encode(pixels, size, expected, cancellationToken);
        await using var input = new BigTiffEncoderTestsSequentialPixelStream(pixels);
        await using var output = new MemoryStream();
        await BigTiffEncoder.EncodeAsync(input, size, output, cancellationToken);
        await Assert.That(output.ToArray().AsSpan().SequenceEqual(expected.WrittenSpan)).IsTrue();
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Checks that a dimension pair whose file offsets would wrap is rejected before any write.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeAsync_FileExceedsLong8Offsets_LeavesDestinationUnchanged(CancellationToken cancellationToken)
    {
        await using var output = new MemoryStream();
        await Assert.That(async () => await BigTiffEncoder.EncodeAsync(
            Stream.Null,
            new(int.MaxValue, int.MaxValue),
            output,
            cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Checks that a pre-cancelled encode leaves the destination unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesDestinationUnchanged()
    {
        var encoded = new ArrayBufferWriter<byte>();
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => BigTiffEncoder.Encode([0, 0, 0, 0], new(1, 1), encoded, token)).Throws<OperationCanceledException>();
        await Assert.That(encoded.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks varied strip counts, odd widths and arbitrary bytes in all four color channels.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedRasters_RoundtripExactly(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 129;
        const int MaximumHeight = 192;
        const int SampleCount = 128;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var rasters = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Raster(size, pixels)));
        await rasters.SampleAsync(raster => RoundtripAsync(raster, cancellationToken), seed: Seed, iter: SampleCount, threads: 1);
    }

    /// <summary>Encodes and checks one generated raster.</summary>
    /// <param name="raster">The source dimensions and packed pixels.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static Task RoundtripAsync(Raster raster, CancellationToken cancellationToken)
    {
        var encoded = new ArrayBufferWriter<byte>();
        BigTiffEncoder.Encode(raster.Pixels, raster.Size, encoded, cancellationToken);
        return AssertDecodedAsync(encoded.WrittenMemory, raster, cancellationToken);
    }

    /// <summary>Checks dimensions and packed straight-alpha samples after decoding.</summary>
    /// <param name="encoded">The encoded BigTIFF file.</param>
    /// <param name="raster">The source dimensions and packed pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertDecodedAsync(ReadOnlyMemory<byte> encoded, Raster raster, CancellationToken cancellationToken)
    {
        var decoded = new byte[raster.Pixels.Length];
        var size = TiffImages.Decode(encoded, 0, decoded, cancellationToken);
        await Assert.That(size).IsEqualTo(raster.Size);
        await Assert.That(decoded.AsSpan().SequenceEqual(raster.Pixels)).IsTrue();
    }

    /// <summary>The input for one roundtrip.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">Packed RGBA8 samples.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
