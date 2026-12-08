// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using HyperCodecs.Compat;
using HyperCodecs.Images;
using HyperCodecs.Images.OpenExr;

namespace HyperCodecs.Tests;

/// <summary>Checks OpenEXR HDR pixels and malformed file boundaries.</summary>
public sealed class OpenExrTests
{
    /// <summary>The scanline fixture width.</summary>
    private const int Width = 37;

    /// <summary>The scanline fixture height, including a partial ZIP block.</summary>
    private const int Height = 19;

    /// <summary>The width of the tiled fixture's stored image.</summary>
    private const int TileImageWidth = 5;

    /// <summary>The height of the tiled fixture's stored image.</summary>
    private const int TileImageHeight = 3;

    /// <summary>An uncompressed FFmpeg fixture.</summary>
    private const string Raw = "none";

    /// <summary>A one-row RLE FFmpeg fixture.</summary>
    private const string RunLength = "rle";

    /// <summary>A one-row ZIP FFmpeg fixture.</summary>
    private const string Zips = "zip1";

    /// <summary>A sixteen-row ZIP FFmpeg fixture.</summary>
    private const string Zip = "zip16";

    /// <summary>An edge-tiled fixture with a negative origin and mixed sample representations.</summary>
    private const string Tiled = "tiles";

    /// <summary>Compares associated HDR samples with reference pixels from FFmpeg.</summary>
    /// <param name="fixture">The fixture's compression suffix.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Raw)]
    [Arguments(RunLength)]
    [Arguments(Zips)]
    [Arguments(Zip)]
    public Task Decode_ScanlineCompression_MatchesReference(string fixture) =>
        VerifyHighDynamicRangeAsync(fixture, new(Width, Height), CancellationToken.None);

    /// <summary>Checks clipped tiles, shuffled physical chunk order, UINT, HALF and FLOAT samples.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Decode_TiledDataWindow_MatchesReference() =>
        VerifyHighDynamicRangeAsync(Tiled, new(TileImageWidth, TileImageHeight), CancellationToken.None);

    /// <summary>Checks that the generic image path clamps HDR values and unassociates alpha.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RedGreenBlueAlpha8_UsesClampedStraightAlpha()
    {
        const byte Quarter = 64;
        const byte Half = 128;
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(Zip), token);
        var size = ImageDecoders.GetSize(source, token);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];

        var decoded = ImageDecoders.Decode(source, pixels, token);

        await Assert.That(decoded).IsEqualTo(new(Width, Height));
        var matches = pixels.AsSpan(0, ImageSize.PixelBytes).SequenceEqual<byte>([byte.MaxValue, Quarter, 0, Half]);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Rejects short buffers before writing either float or byte pixels.</summary>
    /// <param name="cancellationToken">Cancels reading the input and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortDestination_ThrowsBeforeWriting(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(Zip), cancellationToken);
        var length = OpenExrImages.GetSize(source, cancellationToken).RedGreenBlueAlphaByteCount - 1;
        var floats = new float[length];
        var bytes = new byte[length];
        floats[0] = float.MaxValue;
        bytes[0] = byte.MaxValue;

        await Assert.That(() => OpenExrImages.Decode(source, floats, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageDecoders.Decode(source, bytes, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(floats[0]).IsEqualTo(float.MaxValue);
        await Assert.That(bytes[0]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects incomplete offset tables and incomplete compressed payloads.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedZipFile_ThrowsInvalidData()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(Zip), token);
        var header = OpenExrHeader.Read(source, token);
        var output = new float[header.Size.RedGreenBlueAlphaByteCount];

        await Assert.That(() => OpenExrImages.Decode(source.AsMemory(0, header.OffsetTable), output, token)).Throws<InvalidDataException>();
        await Assert.That(() => OpenExrImages.Decode(source.AsMemory(0, source.Length - 1), output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Stops before reading even a malformed input when cancellation is requested.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CanceledInput_ThrowsCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.That(() => OpenExrImages.Decode(ReadOnlyMemory<byte>.Empty, [], cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Exercises deterministic mutations to the chunk table and payload without varying output size.</summary>
    /// <param name="fixture">The compressed fixture to mutate.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(RunLength)]
    [Arguments(Zip)]
    public async Task Decode_MutatedChunks_OnlyRejectsInvalidData(string fixture)
    {
        const int Iterations = 128;
        const int InitialSeed = 763_821;
        const int TimeoutSeconds = 15;
        const int BitsPerByte = 8;
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var token = budget.Token;
        var source = await File.ReadAllBytesAsync(Fixture(fixture), token);
        var header = OpenExrHeader.Read(source, token);
        var output = new float[header.Size.RedGreenBlueAlphaByteCount];
        var mutated = new byte[source.Length];
        var random = new SeededRandom(InitialSeed);
        var rejections = 0;
        for (var trial = 0; trial < Iterations; trial++)
        {
            token.ThrowIfCancellationRequested();
            source.CopyTo(mutated, 0);
            var position = random.Next(header.OffsetTable, source.Length);
            mutated[position] ^= (byte)(1 << random.Next(BitsPerByte));
            try
            {
                _ = OpenExrImages.Decode(mutated, output, token);
            }
            catch (InvalidDataException)
            {
                rejections++;
            }
        }

        await Assert.That(rejections).IsGreaterThan(0);
    }

    /// <summary>Checks that predictor carries cross vector boundaries and restore odd byte counts.</summary>
    /// <param name="length">The expanded chunk size.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <returns>A task representing verification.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(16)]
    [Arguments(17)]
    [Arguments(32)]
    [Arguments(33)]
    [Arguments(63)]
    [Arguments(64)]
    public async Task Expand_PredictedByteRuns_RestoresCarryAndTail(int length, CancellationToken cancellationToken)
    {
        const int Bias = 128;
        const int SampleStep = 29;
        var expected = new byte[length];
        for (var index = 0; index < expected.Length; index++)
        {
            expected[index] = unchecked((byte)((index + 1) * SampleStep));
        }

        var payload = new byte[length + 1];
        payload[0] = unchecked((byte)-length);
        payload[1] = expected[0];
        const int Pair = 2;
        var oddBase = (length + 1) / Pair;
        var previous = expected[0];
        for (var index = 1; index < length; index++)
        {
            var source = index < oddBase ? index * Pair : ((index - oddBase) * Pair) + 1;
            var sample = expected[source];
            payload[index + 1] = unchecked((byte)(sample - previous + Bias));
            previous = sample;
        }

        BoundedZlibSession? zlib = null;
        var actual = new byte[length];
        OpenExrPackedChunk.Expand(payload, OpenExrCompression.RunLength, new byte[length], actual, ref zlib, cancellationToken);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Decodes a fixture and compares the exact little-endian RGBA32F samples.</summary>
    /// <param name="fixture">The fixture suffix.</param>
    /// <param name="size">The expected data-window size.</param>
    /// <param name="cancellationToken">Cancels fixture I/O and decoding.</param>
    /// <returns>A task representing verification.</returns>
    private static async Task VerifyHighDynamicRangeAsync(string fixture, ImageSize size, CancellationToken cancellationToken)
    {
        var path = Fixture(fixture);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var pixels = new float[size.RedGreenBlueAlphaByteCount];

        var actual = OpenExrImages.Decode(source, pixels, cancellationToken);

        await Assert.That(OpenExrImages.GetSize(source, cancellationToken)).IsEqualTo(size);
        await Assert.That(actual).IsEqualTo(size);
        await Assert.That(PixelHash(pixels)).IsEqualTo(expected.Trim());
    }

    /// <summary>Hashes RGBA samples in little-endian byte order on every host.</summary>
    /// <param name="pixels">The decoded samples.</param>
    /// <returns>The uppercase SHA-256 string.</returns>
    private static string PixelHash(Span<float> pixels)
    {
        var bytes = MemoryMarshal.AsBytes(pixels);
        if (!BitConverter.IsLittleEndian)
        {
            foreach (ref var pixel in MemoryMarshal.Cast<float, uint>(pixels))
            {
                pixel = BinaryPrimitives.ReverseEndianness(pixel);
            }
        }

        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    /// <summary>Locates a fixture in the test output directory.</summary>
    /// <param name="name">The fixture suffix.</param>
    /// <returns>The copied fixture path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", $"image-openexr-{name}.exr");
}
