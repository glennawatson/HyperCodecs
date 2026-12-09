// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Djvu;

namespace HyperCodecs.Tests;

/// <summary>Checks the DjVu writer's exact framing and bilevel pixels.</summary>
public sealed class DjvuEncoderTests
{
    /// <summary>The maximum generated width, including partial final mask bytes.</summary>
    private const int MaximumWidth = 129;

    /// <summary>The maximum generated height.</summary>
    private const int MaximumHeight = 33;

    /// <summary>The number of generated page samples.</summary>
    private const int Iterations = 160;

    /// <summary>The repeatable CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Checks bit order across consecutive vector groups and in the padded final byte.</summary>
    /// <param name="cancellationToken">Cancels pixel packing.</param>
    /// <returns>A task that completes after checking the packed row.</returns>
    [Test]
    public async Task Pack_UnalignedRow_StoresLeftmostBlackPixelInHighBit(CancellationToken cancellationToken)
    {
        ReadOnlySpan<byte> values = [0, 1, 1, 0, 1, 0, 0, 1, 1, 1, 0, 1, 1, 1, 1, 0, 0];
        var size = new ImageSize(values.Length, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        byte[] packed = [0xFF, 0xFF, 0xFF];
        FillPixels(values, pixels, cancellationToken);

        DjvuBilevelPixels.Pack(pixels, packed, size, cancellationToken);

        await Assert.That(Convert.ToHexString(packed)).IsEqualTo("962180");
    }

    /// <summary>Verifies exact DjVu v3 framing and the T.6 end marker, with and without IFF alignment.</summary>
    /// <param name="height">The number of white rows.</param>
    /// <param name="expected">The expected document in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels bitmap encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, "41542654464F524D0000002A444A5655494E464F0000000A000100011A002C011601536D6D720000000C4D4D52000001000180080080")]
    [Arguments(9, "41542654464F524D0000002C444A5655494E464F0000000A000100091A002C011601536D6D720000000D4D4D520000010009FF8008008000")]
    public async Task Encode_WhiteRows_WritesExactChunks(int height, string expected, CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(byte.MaxValue);
        var writer = new ArrayBufferWriter<byte>();

        DjvuEncoder.Encode(pixels, size, writer, cancellationToken);

        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(expected);
    }

    /// <summary>Rejects colour or transparency without committing an incomplete form.</summary>
    /// <param name="invalidPixel">A non-bilevel RGBA pixel.</param>
    /// <param name="width">The row width, allowing either a scalar or a full SIMD block.</param>
    /// <param name="cancellationToken">Cancels bitmap encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("A0B0C0FF", 1)]
    [Arguments("00000000", 9)]
    public async Task Encode_NonBilevelPixels_LeavesDestinationEmpty(string invalidPixel, int width, CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(byte.MaxValue);
        Convert.FromHexString(invalidPixel).CopyTo(pixels.AsSpan());
        var writer = new ArrayBufferWriter<byte>();

        await Assert.That(() => DjvuEncoder.Encode(pixels, size, writer, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks cancellation before any document bytes are committed.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_CancelledBeforeWriting_LeavesDestinationEmpty(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var writer = new ArrayBufferWriter<byte>();

        await Assert.That(() => DjvuEncoder.Encode([0, 0, 0, byte.MaxValue], new(1, 1), writer, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks generated black and white layouts over varied dimensions and row padding.</summary>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Encode_GeneratedBilevelPages_PreservesPixels(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.Width * size.Height].Select(values => new PageSample(size, values)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: Seed, iter: Iterations, threads: 1);

    /// <summary>Compares the decoded page's pixels with the generated RGBA input.</summary>
    /// <param name="sample">The generated page size and the bit value of each sample.</param>
    /// <param name="cancellationToken">Cancels packing, encoding and decoding.</param>
    /// <returns>A task representing the pixel comparison.</returns>
    private static async Task AssertRoundTripAsync(PageSample sample, CancellationToken cancellationToken)
    {
        var (size, values) = sample;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        FillPixels(values, pixels, cancellationToken);
        var writer = new ArrayBufferWriter<byte>();
        DjvuEncoder.Encode(pixels, size, writer, cancellationToken);
        var output = new byte[pixels.Length];
        var decodedSize = DjvuImages.Decode(writer.WrittenMemory, 0, output, cancellationToken);

        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Expands generated sample bits to opaque RGBA8.</summary>
    /// <param name="values">One generator byte per pixel with one significant bit.</param>
    /// <param name="pixels">The exact-size destination.</param>
    /// <param name="cancellationToken">Cancels sample expansion.</param>
    private static void FillPixels(ReadOnlySpan<byte> values, Span<byte> pixels, CancellationToken cancellationToken)
    {
        for (var index = 0; index < values.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pixel = pixels.Slice(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            pixel.Fill((values[index] & 1) != 0 ? byte.MaxValue : (byte)0);
            pixel[^1] = byte.MaxValue;
        }
    }

    /// <summary>A compact generated bilevel page.</summary>
    /// <param name="Size">The page dimensions.</param>
    /// <param name="Values">The pixel choices as independent bytes.</param>
    private sealed record PageSample(ImageSize Size, byte[] Values);
}
