// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Exercises FITS framing and sample bit preservation across generated input.</summary>
public sealed class FitsImagesFuzzTests
{
    /// <summary>The greatest rectangular image width to generate.</summary>
    private const int MaximumWidth = 67;

    /// <summary>The greatest rectangular image height to generate.</summary>
    private const int MaximumHeight = 51;

    /// <summary>The count of generated cases per property.</summary>
    private const int Cases = 128;

    /// <summary>The reproducible CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The byte fixture has one header block and one data block.</summary>
    private const int FixtureBlockCount = 2;

    /// <summary>Checks native pixels against independently interpreted big-endian file bits.</summary>
    /// <param name="cancellationToken">Cancels generated reads and writes.</param>
    /// <returns>A task representing the property test.</returns>
    [Test]
    public Task EncodeSamples_GeneratedIntegers_MatchesBigEndianOracle(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Int.Array[size.Width * size.Height].Select(samples => new ImageSamples(size, samples)))
            .SampleAsync(samples => AssertRoundTripAsync(samples, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Checks available SIMD and scalar grayscale paths against independently expanded bytes.</summary>
    /// <param name="cancellationToken">Cancels generated reads and writes.</param>
    /// <returns>A task representing the property test.</returns>
    [Test]
    public Task Encode_GeneratedGrayPixels_PreservesFullRange(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.Width * size.Height].Select(samples => new GraySamples(size, samples)))
            .SampleAsync(samples => AssertGrayRoundTripAsync(samples, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Checks that every generated partial record is rejected before touching the red-green-blue-alpha buffer.</summary>
    /// <param name="cancellationToken">Cancels generated decode attempts.</param>
    /// <returns>A task representing the property test.</returns>
    [Test]
    public Task Decode_TruncatedFile_LeavesTheOutputUntouched(CancellationToken cancellationToken) =>
        Gen.Int[0, (FitsTestFiles.Block * FixtureBlockCount) - 1]
            .SampleAsync(length => AssertTruncationAsync(length, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Checks that a non-ASCII byte anywhere in the first header is rejected as malformed data.</summary>
    /// <param name="cancellationToken">Cancels generated header reads.</param>
    /// <returns>A task representing the property test.</returns>
    [Test]
    public Task GetInformation_NonAsciiHeaderByte_ThrowsInvalidData(CancellationToken cancellationToken) =>
        Gen.Int[0, FitsTestFiles.Block - 1]
            .SampleAsync(offset => AssertInvalidHeaderByteAsync(offset, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Writes and validates the generated array without using the decoder as the byte oracle.</summary>
    /// <param name="generated">The generated image size and native values.</param>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the property assertions.</returns>
    private static async Task AssertRoundTripAsync(ImageSamples generated, CancellationToken cancellationToken)
    {
        var (size, samples) = generated;
        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeSamples(samples, [size.Width, size.Height], FitsScaling.Identity, writer, cancellationToken);
        var decoded = new int[samples.Length];
        var information = FitsImages.ReadRaw(writer.WrittenSpan, decoded, cancellationToken);

        await Assert.That(information.Size).IsEqualTo(size);
        await Assert.That(HasExpectedData(writer.WrittenSpan, samples)).IsTrue();
        await Assert.That(decoded.AsSpan().SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Compares the writer's bytes and the preview's pixels with independent expectations.</summary>
    /// <param name="generated">The image size and grayscale bytes.</param>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>A task representing the property assertions.</returns>
    private static async Task AssertGrayRoundTripAsync(GraySamples generated, CancellationToken cancellationToken)
    {
        const int Blue = 2;
        const int Alpha = ImageSize.PixelBytes - 1;
        var (size, samples) = generated;
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        for (var pixel = 0; pixel < samples.Length; pixel++)
        {
            var index = pixel * ImageSize.PixelBytes;
            expected[index] = samples[pixel];
            expected[index + 1] = samples[pixel];
            expected[index + Blue] = samples[pixel];
            expected[index + Alpha] = byte.MaxValue;
        }

        var writer = new ArrayBufferWriter<byte>();
        var actual = new byte[expected.Length];
        FitsImages.Encode(expected, size, writer, cancellationToken);
        _ = FitsImages.Decode(writer.WrittenSpan, actual, cancellationToken);
        await Assert.That(writer.WrittenSpan.Slice(FitsTestFiles.Block, samples.Length).SequenceEqual(samples)).IsTrue();
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks exact data byte order and the zero padding after it.</summary>
    /// <param name="file">The encoded file.</param>
    /// <param name="samples">The original native samples.</param>
    /// <returns>Whether the samples and logical record lengths match.</returns>
    private static bool HasExpectedData(ReadOnlySpan<byte> file, ReadOnlySpan<int> samples)
    {
        var data = file[FitsTestFiles.Block..];
        foreach (var sample in samples)
        {
            if (BinaryPrimitives.ReadInt32BigEndian(data) != sample)
            {
                return false;
            }

            data = data[sizeof(int)..];
        }

        return file.Length % FitsTestFiles.Block == 0 && !data.ContainsAnyExcept((byte)0);
    }

    /// <summary>Attempts to decode a prefix of a valid file and checks all output bytes.</summary>
    /// <param name="length">The generated truncation offset.</param>
    /// <param name="cancellationToken">Cancels the attempted decode.</param>
    /// <returns>A task representing the property assertions.</returns>
    private static async Task AssertTruncationAsync(int length, CancellationToken cancellationToken)
    {
        const int FixtureRedGreenBlueAlphaBytes = 16;
        const byte Sentinel = 0xA5;
        var source = FitsTestFiles.ByteImage();
        var redGreenBlueAlpha = new byte[FixtureRedGreenBlueAlphaBytes];
        redGreenBlueAlpha.AsSpan().Fill(Sentinel);

        await Assert.That(() => FitsImages.Decode(source.AsSpan(0, length), redGreenBlueAlpha, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(redGreenBlueAlpha.AsSpan().ContainsAnyExcept(Sentinel)).IsFalse();
    }

    /// <summary>Replaces one valid header byte with an invalid value.</summary>
    /// <param name="offset">The generated position in the complete header block.</param>
    /// <param name="cancellationToken">Cancels the attempted parse.</param>
    /// <returns>A task representing the property assertion.</returns>
    private static async Task AssertInvalidHeaderByteAsync(int offset, CancellationToken cancellationToken)
    {
        var source = FitsTestFiles.ByteImage();
        source[offset] = byte.MaxValue;
        await Assert.That(() => FitsImages.GetInformation(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>A generated native image.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Samples">Its consistently shaped native values.</param>
    private sealed record ImageSamples(ImageSize Size, int[] Samples);

    /// <summary>A generated byte array for an opaque grayscale image.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Samples">The original grayscale bytes.</param>
    private sealed record GraySamples(ImageSize Size, byte[] Samples);
}
