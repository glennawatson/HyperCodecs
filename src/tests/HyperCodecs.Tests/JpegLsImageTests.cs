// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegLs;

namespace HyperCodecs.Tests;

/// <summary>Checks the T.87 decoder against reference images and bounded corrupt inputs.</summary>
public sealed class JpegLsImageTests
{
    /// <summary>The width of the eight-bit greyscale fixture.</summary>
    private const int GreyWidth = 77;

    /// <summary>The height of the eight-bit greyscale fixture.</summary>
    private const int GreyHeight = 39;

    /// <summary>The width of the sixteen-bit greyscale fixture.</summary>
    private const int Grey16Width = 37;

    /// <summary>The height of the sixteen-bit greyscale fixture.</summary>
    private const int Grey16Height = 17;

    /// <summary>The width of the RGB fixture.</summary>
    private const int RedGreenBlueWidth = 257;

    /// <summary>The height of the RGB fixture.</summary>
    private const int RedGreenBlueHeight = 193;

    /// <summary>The width of the near-lossless fixture.</summary>
    private const int NearWidth = 73;

    /// <summary>The height of the near-lossless fixture.</summary>
    private const int NearHeight = 37;

    /// <summary>The number of repeatable malformed input trials.</summary>
    private const int FuzzTrials = 192;

    /// <summary>The seed for the fixture mutations.</summary>
    private const int FuzzSeed = 0x4C53;

    /// <summary>The length of SOI followed by SOF55.</summary>
    private const int MarkerPrefixBytes = 4;

    /// <summary>The number of byte mutations per trial.</summary>
    private const int MutationCount = 3;

    /// <summary>A value marking the byte after the active output.</summary>
    private const byte Guard = 0xA5;

    /// <summary>Gets an RGB frame with its channel samples stored in one interleaved pixel.</summary>
    private static ReadOnlySpan<byte> SampleInterleaved =>
    [
        0xFF, 0xD8,
        0xFF, 0xF7, 0x00, 0x11, 0x08, 0x00, 0x01, 0x00, 0x01, 0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x00, 0x03, 0x11, 0x00,
        0xFF, 0xDA, 0x00, 0x0C, 0x03, 0x01, 0x00, 0x02, 0x00, 0x03, 0x00, 0x00, 0x02, 0x00, 0x64, 0x60,
        0xFF, 0xD9,
    ];

    /// <summary>Gets an RGB frame with each component carried in a separate scan.</summary>
    private static ReadOnlySpan<byte> Planar =>
    [
        0xFF, 0xD8,
        0xFF, 0xF7, 0x00, 0x11, 0x08, 0x00, 0x01, 0x00, 0x01, 0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x00, 0x03, 0x11, 0x00,
        0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x50,
        0xFF, 0xDA, 0x00, 0x08, 0x01, 0x02, 0x00, 0x00, 0x00, 0x00, 0x70,
        0xFF, 0xDA, 0x00, 0x08, 0x01, 0x03, 0x00, 0x00, 0x00, 0x00, 0x28,
        0xFF, 0xD9,
    ];

    /// <summary>Gets a grey frame containing two independently coded rows.</summary>
    private static ReadOnlySpan<byte> RestartRows =>
    [
        0xFF, 0xD8,
        0xFF, 0xF7, 0x00, 0x0B, 0x08, 0x00, 0x02, 0x00, 0x01, 0x01, 0x01, 0x11, 0x00,
        0xFF, 0xDD, 0x00, 0x04, 0x00, 0x01,
        0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x50,
        0xFF, 0xD0, 0x50,
        0xFF, 0xD9,
    ];

    /// <summary>Gets a grey frame that supplies its height after the coded scan and has a point transform.</summary>
    private static ReadOnlySpan<byte> DelayedHeight =>
    [
        0xFF, 0xD8,
        0xFF, 0xF7, 0x00, 0x0B, 0x08, 0x00, 0x00, 0x00, 0x01, 0x01, 0x01, 0x11, 0x00,
        0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x00, 0x01, 0x50,
        0xFF, 0xDC, 0x00, 0x04, 0x00, 0x01,
        0xFF, 0xD9,
    ];

    /// <summary>Gets a two-bit frame whose preset limits its samples to the range zero through one.</summary>
    private static ReadOnlySpan<byte> BinaryPreset =>
    [
        0xFF, 0xD8,
        0xFF, 0xF7, 0x00, 0x0B, 0x02, 0x00, 0x01, 0x00, 0x01, 0x01, 0x01, 0x11, 0x00,
        0xFF, 0xF8, 0x00, 0x0D, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x40,
        0xFF, 0xD9,
    ];

    /// <summary>Matches the RGBA bytes produced by the independent FFmpeg codec.</summary>
    /// <param name="name">The fixture base name.</param>
    /// <param name="width">The expected image width.</param>
    /// <param name="height">The expected image height.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments("gray", GreyWidth, GreyHeight)]
    [Arguments("gray16", Grey16Width, Grey16Height)]
    [Arguments("line", RedGreenBlueWidth, RedGreenBlueHeight)]
    [Arguments("near", NearWidth, NearHeight)]
    public async Task Decode_MatchesReference(string name, int width, int height, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", $"image-jpeg-ls-{name}.jls");
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var expectedSize = new ImageSize(width, height);
        var output = new byte[expectedSize.RedGreenBlueAlphaByteCount];
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var decoded = ImageDecoders.Decode(source, output, cancellationToken);
        await Assert.That(size).IsEqualTo(expectedSize);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Reconstructs all three channels from two different scan organizations.</summary>
    /// <param name="sampleInterleaved">Whether to decode one sample-interleaved scan.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_InterleaveModes_PreserveChannelOrder(bool sampleInterleaved, CancellationToken cancellationToken)
    {
        var source = (sampleInterleaved ? SampleInterleaved : Planar).ToArray();
        var output = new byte[ImageSize.PixelBytes];
        byte[] expected = [0x01, 0x02, 0x03, 0xFF];
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that the initial predictor and statistics are reconstructed after RST0.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_RestartMarker_ResetsContext(CancellationToken cancellationToken)
    {
        const int Height = 2;
        var size = new ImageSize(1, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        byte[] expected = [0x01, 0x01, 0x01, 0xFF, 0x01, 0x01, 0x01, 0xFF];
        await Assert.That(ImageDecoders.Decode(RestartRows.ToArray(), output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks a height defined by DNL and a nonzero inverse point transform.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_DelayedHeight_AppliesPointTransform(CancellationToken cancellationToken)
    {
        var source = DelayedHeight.ToArray();
        var size = new ImageSize(1, 1);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        byte[] expected = [0x02, 0x02, 0x02, 0xFF];
        await Assert.That(ImageDecoders.GetSize(source, cancellationToken)).IsEqualTo(size);
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks a run interruption at the maximum of a custom sample range.</summary>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_CustomMaximum_ScalesTheOutput(CancellationToken cancellationToken)
    {
        var output = new byte[ImageSize.PixelBytes];
        byte[] expected = [0xFF, 0xFF, 0xFF, 0xFF];
        await Assert.That(ImageDecoders.Decode(BinaryPreset.ToArray(), output, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks truncation and mutation of structurally recognizable JPEG-LS data.</summary>
    /// <param name="cancellationToken">Cancels all fuzz trials.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_MutatedStreams_StayWithinDestination(CancellationToken cancellationToken)
    {
        var random = new SeededRandom(FuzzSeed);
        var seed = SampleInterleaved.ToArray();
        var trial = new byte[seed.Length];
        var output = new byte[ImageSize.PixelBytes + 1];
        output[^1] = Guard;
        for (var iteration = 0; iteration < FuzzTrials; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            seed.CopyTo(trial, 0);
            var length = random.Next(MarkerPrefixBytes + 1, seed.Length + 1);
            for (var mutation = 0; mutation < MutationCount; mutation++)
            {
                var position = random.Next(MarkerPrefixBytes, length);
                trial[position] ^= (byte)(1 << random.Next(sizeof(ulong)));
            }

            TryDecode(trial.AsSpan(0, length), output.AsSpan(0, ImageSize.PixelBytes), cancellationToken);
        }

        await Assert.That(output[^1]).IsEqualTo(Guard);
    }

    /// <summary>Accepts a clean rejection of a bad or unsupported trial, but not a runtime error.</summary>
    /// <param name="source">One bounded trial stream.</param>
    /// <param name="output">The fixed-size output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void TryDecode(ReadOnlySpan<byte> source, Span<byte> output, CancellationToken cancellationToken)
    {
        try
        {
            if (JpegLsImage.GetSize(source, cancellationToken).RedGreenBlueAlphaByteCount <= output.Length)
            {
                _ = JpegLsImage.Decode(source, output, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // Either rejection is a documented result for untrusted input.
        }
    }
}
