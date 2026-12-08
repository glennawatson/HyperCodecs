// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig;

namespace HyperCodecs.Tests;

/// <summary>Checks JBIG1 encoding against a normative vector and generated bilevel scan lines.</summary>
public sealed class JbigEncoderTests
{
    /// <summary>The maximum generated image width, including partial-byte widths.</summary>
    private const int MaximumWidth = 79;

    /// <summary>The maximum generated image height, reaching into the second stripe.</summary>
    private const int MaximumHeight = JbigEncoder.StripeRows + 13;

    /// <summary>The number of generated round trips.</summary>
    private const int GeneratedCases = 128;

    /// <summary>The deterministic seed for the generated images.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of packed bits in the standard's input bytes.</summary>
    private const int ByteBits = 8;

    /// <summary>Checks the exact protected stripe produced by the T.82 section 7.1 arithmetic trace.</summary>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_ArithmeticTrace_MatchesNormativeProtectedPayload(CancellationToken cancellationToken)
    {
        var pixels = Convert.FromHexString("05E000008B0001C4170000347FFF1A3F951B05D81D17E7700000000006560E6A");
        var contexts = Convert.FromHexString("0FE000000F0000F0FF0000000000000000000000000000000000000000000000");
        var output = new ArrayBufferWriter<byte>();
        WriteArithmeticTrace(pixels, contexts, output, cancellationToken);
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo("6989995C32EAFAA0D5FF00527FFF00FF00FF00C00000003FFF002D208291");
    }

    /// <summary>Checks the exact BIH and normal stripe terminator for a one-pixel white image.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OneWhitePixel_WritesHeaderAndEmptyStripe(CancellationToken cancellationToken)
    {
        var pixels = Convert.FromHexString("FFFFFFFF");
        var output = new ArrayBufferWriter<byte>();
        JbigEncoder.Encode(pixels, new(1, 1), output, cancellationToken);
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo("0000010000000001000000010000008000000008FF02");
    }

    /// <summary>Checks that prediction and context state are preserved from one normal stripe to the next.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MatchingLinesAcrossStripeBoundary_RoundTripsExactly(CancellationToken cancellationToken)
    {
        const int Width = 19;
        const int Height = JbigEncoder.StripeRows + 1;
        var size = new ImageSize(Width, Height);
        var samples = new byte[Width * Height];
        samples.AsSpan(Width).Fill(1);
        await AssertRoundTripAsync(new(size, samples), cancellationToken);
    }

    /// <summary>Rejects color or transparency before modifying the output.</summary>
    /// <param name="redGreenBlueAlpha">A non-bilevel input pixel in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("808080FF")]
    [Arguments("00000000")]
    public async Task Encode_NonBilevelPixel_LeavesWriterEmpty(string redGreenBlueAlpha, CancellationToken cancellationToken)
    {
        var pixels = Convert.FromHexString(redGreenBlueAlpha);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => JbigEncoder.Encode(pixels, new(1, 1), output, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Honors a canceled token before committing header bytes.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_AlreadyCanceled_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var pixels = Convert.FromHexString("000000FF");
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => JbigEncoder.Encode(pixels, new(1, 1), output, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Round-trips seeded bilevel images of varied sizes through the format decoder.</summary>
    /// <param name="cancellationToken">Cancels the generated round trips.</param>
    /// <returns>A task representing the generated checks.</returns>
    [Test]
    public Task Encode_GeneratedBilevelImages_RoundTripExactly(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.Width * size.Height].Select(samples => new BilevelImage(size, samples)))
            .SampleAsync(image => AssertRoundTripAsync(image, cancellationToken), seed: Seed, iter: GeneratedCases, threads: 1);

    /// <summary>Encodes all decisions in the T.82 arithmetic trace using its one-bit context labels.</summary>
    /// <param name="pixels">The trace decisions, packed from most to least significant bit.</param>
    /// <param name="contexts">The matching context labels, packed like the decisions.</param>
    /// <param name="destination">The writer to receive the protected payload alone.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void WriteArithmeticTrace(ReadOnlySpan<byte> pixels, ReadOnlySpan<byte> contexts, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        const int ContextCount = 2;
        const int ScratchBytes = 7;
        Span<byte> states = stackalloc byte[ContextCount];
        states.Clear();
        Span<byte> scratch = stackalloc byte[ScratchBytes];
        var stripe = new JbigStripeWriter(destination, scratch, cancellationToken);
        var encoder = new JbigArithmeticEncoder(stripe, states);
        for (var index = 0; index < pixels.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var bit = ByteBits - 1; bit >= 0; bit--)
            {
                encoder.Write((contexts[index] >> bit) & 1, (pixels[index] >> bit) & 1);
            }
        }

        encoder.Finish();
    }

    /// <summary>Encodes the supplied bits as RGBA8 pixels and compares the decoded image.</summary>
    /// <param name="image">The dimensions and bytes supplying the black bits.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the comparison.</returns>
    private static async Task AssertRoundTripAsync(BilevelImage image, CancellationToken cancellationToken)
    {
        var (size, bits) = image;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < bits.Length; index++)
        {
            var pixel = pixels.AsSpan(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            pixel.Fill((bits[index] & 1) == 0 ? byte.MaxValue : (byte)0);
            pixel[^1] = byte.MaxValue;
        }

        var encoded = new ArrayBufferWriter<byte>();
        JbigEncoder.Encode(pixels, size, encoded, cancellationToken);
        var decoded = new byte[pixels.Length];
        var decodedSize = JbigImages.Decode(encoded.WrittenSpan, decoded, cancellationToken);
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>An image with the foreground bit in the low bit of each sample.</summary>
    /// <param name="Size">The number of columns and rows.</param>
    /// <param name="Samples">The bytes supplying the image's foreground bits.</param>
    private sealed record BilevelImage(ImageSize Size, byte[] Samples);
}
