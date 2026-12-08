// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks exact T.4 framing and generated Group 3 page and TIFF-FX strip round trips.</summary>
public sealed class CcittGroup3EncoderTests
{
    /// <summary>The number of actual columns in the known codeword tests.</summary>
    private const int KnownWidth = 2;

    /// <summary>The number of scan lines in the two-row cases.</summary>
    private const int TwoRows = 2;

    /// <summary>The largest generated width.</summary>
    private const int MaximumWidth = 157;

    /// <summary>The largest generated height.</summary>
    private const int MaximumHeight = 63;

    /// <summary>The count of generated round trips for each framing choice.</summary>
    private const int GeneratedCases = 128;

    /// <summary>The fixed seed used to reproduce a generated case.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Checks the initial line code, a two-pixel white run and exactly six closing line codes.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeGroup3_WhiteRow_WritesExactRtc(CancellationToken cancellationToken)
    {
        const string twoLineCodes = "001001";
        var output = new ArrayBufferWriter<byte>();
        CcittFax.EncodeGroup3([0x3F], new(KnownWidth, 1), output, cancellationToken);
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo($"0017{twoLineCodes}{twoLineCodes}{twoLineCodes}");
    }

    /// <summary>Checks an initial zero-length white run and unaligned line codes without an RTC.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeTiffFax_BlackThenWhite_UsesExactFillOrderTwoBytes(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        CcittGroup3Encoder.EncodeTiffFax([0xFF, 0x3F], new(KnownWidth, TwoRows), output, cancellationToken);
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo("00C83A003A");
    }

    /// <summary>Round-trips white and black runs that each need repeated maximum make-up codes.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeGroup3_LongRows_PreservesBothRunColors(CancellationToken cancellationToken)
    {
        const int width = 6_201;
        var options = new CcittFaxOptions(new(width, TwoRows), CcittFaxCompression.Group3OneDimensional, false);
        var pixels = new byte[options.PackedByteCount];
        pixels.AsSpan(options.RowBytes).Fill(byte.MaxValue);
        await AssertRoundTripAsync(new(options.Size, pixels), tiffStrip: false, cancellationToken);
    }

    /// <summary>Rejects rows that do not match the declared dimensions before writing a line delimiter.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeGroup3_ShortInput_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => CcittFax.EncodeGroup3([], new(1, 1), output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Observes a cancellation request before writing any Group 3 data.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeGroup3_CancelledBeforeWriting_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => CcittFax.EncodeGroup3([0], new(1, 1), output, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Generates arbitrary packed pixels, including padding garbage, for both fill orders.</summary>
    /// <param name="tiffStrip">Whether to emit the TIFF-FX strip framing.</param>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task Encode_GeneratedPixels_PreservesOnlyDeclaredSamples(bool tiffStrip, CancellationToken cancellationToken) =>
        Gen.Select(
                Gen.Int[1, MaximumWidth],
                Gen.Int[1, MaximumHeight],
                static (width, height) => new CcittFaxOptions(new(width, height), CcittFaxCompression.Group3OneDimensional, false))
            .SelectMany(static options => Gen.Byte.Array[options.PackedByteCount].Select(pixels => new GeneratedBitmap(options.Size, pixels)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, tiffStrip, cancellationToken), seed: Seed, iter: GeneratedCases, threads: 1);

    /// <summary>Checks every sample after encoding and decoding the chosen Group 3 framing.</summary>
    /// <param name="sample">The packed image, including padding bits.</param>
    /// <param name="tiffStrip">Whether to use TIFF-FX strip output.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(GeneratedBitmap sample, bool tiffStrip, CancellationToken cancellationToken)
    {
        var (size, pixels) = sample;
        var output = new ArrayBufferWriter<byte>();
        if (tiffStrip)
        {
            CcittGroup3Encoder.EncodeTiffFax(pixels, size, output, cancellationToken);
        }
        else
        {
            CcittFax.EncodeGroup3(pixels, size, output, cancellationToken);
        }

        var options = new CcittFaxOptions(size, CcittFaxCompression.Group3OneDimensional, tiffStrip);
        var decoded = new byte[options.PackedByteCount];
        CcittFax.Decode(output.WrittenSpan, decoded, options, cancellationToken);
        var expected = pixels.AsSpan().ToArray();
        ClearPadding(expected, options);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Removes trailing input bits outside the declared width before comparing rows.</summary>
    /// <param name="pixels">The expected packed rows.</param>
    /// <param name="options">The dimensions of the image.</param>
    private static void ClearPadding(Span<byte> pixels, CcittFaxOptions options)
    {
        var trailing = options.Size.Width & FaxBits.ByteMask;
        if (trailing == 0)
        {
            return;
        }

        var stride = options.RowBytes;
        var keep = (byte)(byte.MaxValue << (FaxBits.BitsPerByte - trailing));
        for (var offset = stride - 1; offset < pixels.Length; offset += stride)
        {
            pixels[offset] &= keep;
        }
    }

    /// <summary>Pairs a generated bitmap's dimensions with its packed rows.</summary>
    /// <param name="Size">The width and height.</param>
    /// <param name="Pixels">The packed image data.</param>
    private sealed record GeneratedBitmap(ImageSize Size, byte[] Pixels);
}
