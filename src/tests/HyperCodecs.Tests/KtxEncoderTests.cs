// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks KTX 1 and KTX 2 output against independent file bytes and generated images.</summary>
public sealed class KtxEncoderTests
{
    /// <summary>The maximum generated image side in pixels.</summary>
    private const int MaximumEdge = 39;

    /// <summary>The number of generated cases in a fuzz test.</summary>
    private const int FuzzCases = 96;

    /// <summary>The reproducible CsCheck generator seed.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>Checks the exact OpenGL header, orientation entry, size field and pixels.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeVersion1_WritesExactRedGreenBlueAlphaTexture(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write("outer"u8);
        KtxImages.EncodeVersion1([0x12, 0x23, 0x34, 0x45], new(1, 1), writer, cancellationToken);
        const string Expected =
            "6F75746572AB4B5458203131BB0D0A1A0A"
            + "01020304011400000100000008190000438C000008190000"
            + "0100000001000000000000000000000001000000010000001C000000"
            + "170000004B54586F7269656E746174696F6E00533D722C543D640000"
            + "0400000012233445";
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks the exact Vulkan header, size index, basic descriptor, and native orientation.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task EncodeVersion2_WritesExactRedGreenBlueAlphaTexture(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        KtxImages.EncodeVersion2([0x12, 0x23, 0x34, 0x45], new(1, 1), writer, cancellationToken);
        const string Expected =
            "AB4B5458203230BB0D0A1A0A"
            + "2B0000000100000001000000010000000000000000000000010000000100000000000000"
            + "680000005C000000C40000001800000000000000000000000000000000000000"
            + "DC0000000000000004000000000000000400000000000000"
            + "5C000000000000000200580001010200000000000400000000000000"
            + "000007000000000000000000FF000000"
            + "080007010000000000000000FF000000"
            + "100007020000000000000000FF000000"
            + "1800071F0000000000000000FF000000"
            + "120000004B54586F7269656E746174696F6E00726400000012233445";
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks that supercompression keeps an odd-sized texture's texel layout and values.</summary>
    /// <param name="encoding">The format used before supercompression.</param>
    /// <param name="cancellationToken">Cancels writing or reading.</param>
    /// <returns>The file length and reconstructed sample assertions.</returns>
    [Test]
    [Arguments(KtxTextureEncoding.RedGreenBlueAlpha8)]
    [Arguments(KtxTextureEncoding.Bc7)]
    public async Task EncodeVersion2Zstandard_OddTexture_PreservesTexels(KtxTextureEncoding encoding, CancellationToken cancellationToken)
    {
        const int Width = 65;
        const int Height = 17;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var pattern = "\x25\x39\x43\x7F"u8;
        for (var offset = 0; offset < pixels.Length; offset += pattern.Length)
        {
            pattern.CopyTo(pixels.AsSpan(offset));
        }

        var uncompressed = new ArrayBufferWriter<byte>();
        var supercompressed = new ArrayBufferWriter<byte>();
        KtxImages.EncodeVersion2(pixels, size, encoding, uncompressed, cancellationToken);
        KtxImages.EncodeVersion2Zstandard(pixels, size, encoding, supercompressed, cancellationToken);
        var expected = new byte[pixels.Length];
        var actual = new byte[pixels.Length];
        await Assert.That(supercompressed.WrittenCount < uncompressed.WrittenCount).IsTrue();
        await Assert.That(KtxImages.Decode(uncompressed.WrittenSpan, expected, cancellationToken)).IsEqualTo(size);
        await Assert.That(KtxImages.Decode(supercompressed.WrittenSpan, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that invalid arguments and cancellation are rejected before writing.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Encode_RejectedInputDoesNotWrite(CancellationToken cancellationToken)
    {
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await canceled.CancelAsync();
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => KtxImages.EncodeVersion1([], new(1, 1), writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => KtxImages.EncodeVersion2([], default, writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => KtxImages.EncodeVersion2(new byte[ImageSize.PixelBytes], new(1, 1), writer, canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Fuzzes both writers using generated RGBA rasters and checks exact decoded bytes.</summary>
    /// <param name="version2">Whether to write the KTX 2 file version.</param>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    /// <returns>The property test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task Encode_GeneratedRastersRoundTrip(bool version2, CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumEdge], Gen.Int[1, MaximumEdge], static (width, height) => new ImageSize(width, height))
            .SelectMany(size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Sample(size, pixels)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, version2, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Checks that arbitrary truncation cannot yield an out-of-bounds read.</summary>
    /// <param name="version2">Whether to truncate a KTX 2 file.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The property test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task Decode_FuzzedTruncationIsRejected(bool version2, CancellationToken cancellationToken)
    {
        const int Edge = 9;
        var size = new ImageSize(Edge, Edge);
        var writer = new ArrayBufferWriter<byte>();
        Write(new byte[size.RedGreenBlueAlphaByteCount], size, writer, version2, cancellationToken);
        var file = writer.WrittenMemory;
        return Gen.Int[0, file.Length - 1].SampleAsync(
            length => AssertTruncatedAsync(file[..length], cancellationToken),
            seed: FuzzSeed,
            iter: FuzzCases,
            threads: 1);
    }

    /// <summary>Checks one generated image and its destination boundaries.</summary>
    /// <param name="sample">The generated pixels and size.</param>
    /// <param name="version2">Whether to write KTX 2.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRoundTripAsync(Sample sample, bool version2, CancellationToken token)
    {
        var (size, pixels) = sample;
        var writer = new ArrayBufferWriter<byte>();
        Write(pixels, size, writer, version2, token);
        var destination = new byte[pixels.Length + sizeof(uint)];
        destination.AsSpan().Fill(0xA5);
        var decoded = KtxImages.Decode(writer.WrittenSpan, destination.AsSpan(1), token);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(destination.AsSpan(1, pixels.Length).SequenceEqual(pixels)).IsTrue();
        await Assert.That(destination[0]).IsEqualTo((byte)0xA5);
        await Assert.That(destination[^1]).IsEqualTo((byte)0xA5);
    }

    /// <summary>Asserts that a truncated file fails with a format exception.</summary>
    /// <param name="file">The truncated file.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertTruncatedAsync(ReadOnlyMemory<byte> file, CancellationToken token) =>
        await Assert.That(() => KtxImages.GetSize(file.Span, token)).Throws<InvalidDataException>();

    /// <summary>Writes a file using the specified version.</summary>
    /// <param name="pixels">The input pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="writer">The destination writer.</param>
    /// <param name="version2">Whether to write KTX 2.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void Write(byte[] pixels, ImageSize size, ArrayBufferWriter<byte> writer, bool version2, CancellationToken token)
    {
        if (version2)
        {
            KtxImages.EncodeVersion2(pixels, size, writer, token);
        }
        else
        {
            KtxImages.EncodeVersion1(pixels, size, writer, token);
        }
    }

    /// <summary>A generated RGBA raster and its dimensions.</summary>
    /// <param name="Size">The image size.</param>
    /// <param name="Pixels">The packed bytes.</param>
    private sealed record Sample(ImageSize Size, byte[] Pixels);
}
