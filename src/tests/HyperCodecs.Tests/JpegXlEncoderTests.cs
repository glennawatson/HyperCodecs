// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegXl;

namespace HyperCodecs.Tests;

/// <summary>Checks the lossless JPEG XL Modular still profile and its codestream syntax.</summary>
public sealed class JpegXlEncoderTests
{
    /// <summary>The maximum generated axis in the bounded property test.</summary>
    private const int MaximumGeneratedSide = 35;

    /// <summary>The number of required generated round trips.</summary>
    private const int FuzzIterations = 128;

    /// <summary>The maximum time in milliseconds for the generated round trips.</summary>
    private const int FuzzTimeoutMilliseconds = 30_000;

    /// <summary>Checks a hand-derived 1 by 1 codestream with four zero residuals.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the entire codestream matches.</returns>
    [Test]
    public async Task Encode_TransparentBlackPixel_WritesExpectedCodestream(CancellationToken cancellationToken)
    {
        // ISO/IEC 18181-1 B.2, C.2.4, D, F.3 and H.3: headers, a 12-byte TOC entry and four zero residuals.
        var expected = Convert.FromHexString("FF0A0000008095080010003000CB2F152A8413C6C6D0FE7F00");
        var output = new ArrayBufferWriter<byte>();
        JpegXlEncoder.Encode([0, 0, 0, 0], new(1, 1), output, cancellationToken);
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks both signed residual extremes and RGB samples under transparent alpha.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when every RGBA byte matches.</returns>
    [Test]
    public async Task Encode_MixedOpacityAndExtremes_PreservesAllSampleBytes(CancellationToken cancellationToken)
    {
        const int Side = 2;
        var pixels = Convert.FromHexString("FF00800000FF000001807FFFFF110080");
        await Assert.That(RoundTrips(new(Side, Side), pixels, cancellationToken)).IsTrue();
    }

    /// <summary>Checks the dimension and group-size selectors at their boundary values.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when dimensions and samples match.</returns>
    [Test]
    [Arguments(128, 2)]
    [Arguments(129, 1)]
    [Arguments(512, 1)]
    [Arguments(513, 9)]
    [Arguments(1024, 3)]
    [Arguments(3, 1024)]
    public async Task Encode_GroupAndDimensionBoundaries_RoundTrips(int width, int height, CancellationToken cancellationToken)
    {
        const int Seed = 7_083;
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(pixels);
        await Assert.That(RoundTrips(size, pixels, cancellationToken)).IsTrue();
    }

    /// <summary>Rejects a dimension that does not fit the supported single-group profile.</summary>
    /// <returns>A task that completes when the request is rejected without publishing data.</returns>
    [Test]
    public async Task Encode_OutsideSingleGroup_RejectsBeforeWriting()
    {
        const int UnsupportedWidth = 1_025;
        var size = new ImageSize(UnsupportedWidth, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => JpegXlEncoder.Encode(pixels, size, output, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that pre-cancelled work does not append a partial image.</summary>
    /// <returns>A task that completes when cancellation is observed.</returns>
    [Test]
    public async Task Encode_PreCancelled_DoesNotWrite()
    {
        var destination = new ArrayBufferWriter<byte>();
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => JpegXlEncoder.Encode([0x81, 0x40, 0x20, 0], new(1, 1), destination, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks the exact channel bytes across generated dimensions and arbitrary RGBA samples.</summary>
    /// <param name="cancellationToken">Cancels generated round trips.</param>
    /// <returns>A task that completes after the requested generated cases.</returns>
    [Test]
    [Timeout(FuzzTimeoutMilliseconds)]
    public async Task Encode_GeneratedImages_RoundTripsLosslessly(CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        var tested = 0;
        var dimensions = Gen.Select(
            Gen.Int[1, MaximumGeneratedSide],
            Gen.Int[1, MaximumGeneratedSide],
            static (width, height) => new ImageSize(width, height));
        var samples = dimensions.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Image(size, pixels)));
        samples.Sample(
            image =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                tested++;
                return RoundTrips(image.Size, image.Pixels, cancellationToken);
            },
            seed: Seed,
            iter: FuzzIterations,
            threads: 1);
        await Assert.That(tested).IsGreaterThanOrEqualTo(FuzzIterations);
    }

    /// <summary>Checks dimensions before decoding, then compares the RGBA bytes.</summary>
    /// <param name="size">The source dimensions.</param>
    /// <param name="pixels">The source channel bytes.</param>
    /// <param name="cancellationToken">Cancels either codec.</param>
    /// <returns>Whether the original size and samples survive encoding.</returns>
    private static bool RoundTrips(ImageSize size, byte[] pixels, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        JpegXlEncoder.Encode(pixels, size, output, cancellationToken);
        if (ImageDecoders.GetSize(output.WrittenSpan, cancellationToken) != size)
        {
            return false;
        }

        var decoded = new byte[pixels.Length];
        var decodedSize = ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken);
        return decodedSize == size && decoded.AsSpan().SequenceEqual(pixels);
    }

    /// <summary>The geometry and channel bytes of one generated raster.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The exact packed RGBA bytes.</param>
    private sealed record Image(ImageSize Size, byte[] Pixels);
}
