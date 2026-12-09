// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Tests;

/// <summary>Checks the BMP writer against V4 header bytes and known RGBA samples.</summary>
public sealed class BmpEncoderTests
{
    /// <summary>The width and height of the two-row exact-value case.</summary>
    private const int ExactSide = 2;

    /// <summary>The first byte of the pixel data after both headers.</summary>
    private const int ExpectedPixelOffset = 122;

    /// <summary>The maximum request allowed in the segmented writer test.</summary>
    private const int BlockLimit = 16_384;

    /// <summary>A row wider than two complete output blocks.</summary>
    private const int WideImage = 8_193;

    /// <summary>The largest width and height used by the generated-image test.</summary>
    private const int GeneratedSide = 43;

    /// <summary>The number of generated images to test.</summary>
    private const int GeneratedImages = 128;

    /// <summary>The BMP file header and V4 fields up to the end of the colour-space identifier.</summary>
    private const string ExpectedHeader =
        "424D8A000000000000007A000000"
        + "6C00000002000000FEFFFFFF01002000030000001000000000000000000000000000000000000000"
        + "0000FF0000FF0000FF000000000000FF42475273";

    /// <summary>Checks the entire file, including masks, reserved bytes, row order and per-pixel alpha.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TwoRowsWithMixedAlpha_WritesExactBmp(CancellationToken cancellationToken)
    {
        var redGreenBlueAlpha = Convert.FromHexString("11223300AABBCC01010203808899AAFF");
        var blueGreenRedAlpha = Convert.FromHexString("33221100CCBBAA0103020180AA9988FF");
        var expected = new byte[ExpectedPixelOffset + blueGreenRedAlpha.Length];
        Convert.FromHexString(ExpectedHeader).CopyTo(expected.AsSpan());
        blueGreenRedAlpha.CopyTo(expected.AsSpan(ExpectedPixelOffset));
        var writer = new ArrayBufferWriter<byte>();

        BmpEncoder.Encode(redGreenBlueAlpha, new(ExactSide, ExactSide), writer, cancellationToken);

        await Assert.That(writer.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies that a row wider than two blocks is accepted without a large contiguous request.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_WideRow_BoundsRequestsAndPreservesPixels(CancellationToken cancellationToken)
    {
        var size = new ImageSize(WideImage, 1);
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(0).NextBytes(redGreenBlueAlpha);
        var writer = new RequestTrackingWriter();

        BmpEncoder.Encode(redGreenBlueAlpha, size, writer, cancellationToken);

        await Assert.That(writer.LargestRequest).IsLessThanOrEqualTo(BlockLimit);
        await Assert.That(DecodesExactly(writer.WrittenMemory, size, redGreenBlueAlpha, cancellationToken)).IsTrue();
    }

    /// <summary>Verifies that cancellation before encoding leaves the writer unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_Cancelled_WritesNothing()
    {
        var writer = new ArrayBufferWriter<byte>();
        var redGreenBlueAlpha = new byte[ImageSize.PixelBytes];
        var cancellationToken = new CancellationToken(canceled: true);

        await Assert.That(() => BmpEncoder.Encode(redGreenBlueAlpha, new(1, 1), writer, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks random straight-alpha images with shrinkable shapes and pixel values.</summary>
    /// <param name="cancellationToken">Cancels generation, encoding and decoding.</param>
    [Test]
    public void Encode_GeneratedPixels_RoundTripsExactly(CancellationToken cancellationToken)
    {
        var shapes = Gen.Select(Gen.Int[1, GeneratedSide], Gen.Int[1, GeneratedSide], static (width, height) => new ImageSize(width, height));
        var cases = Gen.SelectMany(
            shapes,
            static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount],
            static (size, redGreenBlueAlpha) => new SampleImage(size, redGreenBlueAlpha));
        cases.Sample(
            image => RoundTrips(image, cancellationToken),
            iter: GeneratedImages,
            threads: 1);
    }

    /// <summary>Encodes one generated image and checks its dimensions and pixels after decoding.</summary>
    /// <param name="image">The generated image.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether decoding reproduces the dimensions and every sample.</returns>
    private static bool RoundTrips(SampleImage image, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        BmpEncoder.Encode(image.Pixels, image.Size, writer, cancellationToken);
        return DecodesExactly(writer.WrittenMemory, image.Size, image.Pixels, cancellationToken);
    }

    /// <summary>Checks that the entire encoded payload fits the image and decodes losslessly.</summary>
    /// <param name="encoded">The complete BMP file.</param>
    /// <param name="size">The original dimensions.</param>
    /// <param name="redGreenBlueAlpha">The original packed RGBA pixels.</param>
    /// <param name="cancellationToken">Cancels probing and decoding.</param>
    /// <returns>Whether the file preserves size and samples.</returns>
    private static bool DecodesExactly(ReadOnlyMemory<byte> encoded, ImageSize size, ReadOnlySpan<byte> redGreenBlueAlpha, CancellationToken cancellationToken)
    {
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        return encoded.Length == ExpectedPixelOffset + actual.Length
            && BmpImages.GetSize(encoded.Span, cancellationToken) == size
            && BmpImages.Decode(encoded, actual, cancellationToken) == size
            && actual.AsSpan().SequenceEqual(redGreenBlueAlpha);
    }

    /// <summary>Records the largest span requested by the encoder.</summary>
    private sealed class RequestTrackingWriter : IBufferWriter<byte>
    {
        /// <summary>The backing store for test output.</summary>
        private readonly ArrayBufferWriter<byte> _writer = new();

        /// <summary>Gets the completed BMP file.</summary>
        internal ReadOnlyMemory<byte> WrittenMemory => _writer.WrittenMemory;

        /// <summary>Gets the largest requested size hint.</summary>
        internal int LargestRequest { get; private set; }

        /// <inheritdoc/>
        void IBufferWriter<byte>.Advance(int count) => _writer.Advance(count);

        /// <inheritdoc/>
        Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint)
        {
            LargestRequest = Math.Max(LargestRequest, sizeHint);
            return _writer.GetMemory(sizeHint);
        }

        /// <inheritdoc/>
        Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint)
        {
            LargestRequest = Math.Max(LargestRequest, sizeHint);
            return _writer.GetSpan(sizeHint);
        }
    }

    /// <summary>A size and its generated pixels.</summary>
    /// <param name="Size">The generated dimensions.</param>
    /// <param name="Pixels">The generated packed RGBA samples.</param>
    private sealed record SampleImage(ImageSize Size, byte[] Pixels);
}
