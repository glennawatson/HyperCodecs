// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks Radiance RGBE sample values, scanline ordering, and damaged files.</summary>
public sealed class RadianceImagesTests
{
    /// <summary>The width of the orientation fixture.</summary>
    private const int OrientationWidth = 3;

    /// <summary>The height of the orientation fixture.</summary>
    private const int OrientationHeight = 2;

    /// <summary>The number of float samples per pixel.</summary>
    private const int PixelSamples = 3;

    /// <summary>The red channel value of the first pixel in the orientation fixture.</summary>
    private const float FirstRed = 128.5F;

    /// <summary>The number of float samples in one eight-pixel fixture.</summary>
    private const int SampleCount = 24;

    /// <summary>The resolution line for one eight-pixel scanline.</summary>
    private const string SingleScanlineResolution = "-Y 1 +X 8";

    /// <summary>Gets the low and high bit masks applied to each byte of fuzz input.</summary>
    private static ReadOnlySpan<byte> MutationMasks => [0x01, 0x80];

    /// <summary>Gets one scanline with literal and repeated packets.</summary>
    private static ReadOnlySpan<byte> PlanarPayload => [0x02, 0x02, 0x00, 0x08, 0x84, 0x80, 0x04, 0x81, 0x82, 0x83, 0x84, 0x08, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x88, 0x20, 0x88, 0x82];

    /// <summary>Maps every stored orientation to the same top-down coordinate system.</summary>
    /// <param name="resolution">The file's axis order and directions.</param>
    /// <param name="expectedOrder">The positions of stored pixels in the top-down image.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("-Y 2 +X 3", "012345")]
    [Arguments("-Y 2 -X 3", "210543")]
    [Arguments("+Y 2 +X 3", "345012")]
    [Arguments("+Y 2 -X 3", "543210")]
    [Arguments("+X 3 -Y 2", "024135")]
    [Arguments("+X 3 +Y 2", "135024")]
    [Arguments("-X 3 -Y 2", "420531")]
    [Arguments("-X 3 +Y 2", "531420")]
    public async Task DecodeResolutionOrientationsReturnsTopDownPixels(string resolution, string expectedOrder, CancellationToken cancellationToken)
    {
        var source = Fixture(resolution, [0x80, 0, 0, 0x88, 0x81, 0, 0, 0x88, 0x82, 0, 0, 0x88, 0x83, 0, 0, 0x88, 0x84, 0, 0, 0x88, 0x85, 0, 0, 0x88]);
        var size = new ImageSize(OrientationWidth, OrientationHeight);
        var pixels = new float[RadianceImages.GetSampleCount(size)];

        await Assert.That(RadianceImages.GetSize(source, cancellationToken)).IsEqualTo(size);
        await Assert.That(RadianceImages.Decode(source, pixels, cancellationToken)).IsEqualTo(size);
        for (var index = 0; index < expectedOrder.Length; index++)
        {
            await Assert.That(pixels[index * PixelSamples]).IsEqualTo(FirstRed + (expectedOrder[index] - '0'));
        }
    }

    /// <summary>Decodes two planes of literals, runs in a third plane, and a shared exponent.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanarPacketsExpandsLinearRedGreenBlue(CancellationToken cancellationToken)
    {
        var source = Fixture(SingleScanlineResolution, PlanarPayload);
        var pixels = new float[SampleCount];
        float[] expected =
        [
            2.0078125F, 0.0078125F, 0.5078125F,
            2.0078125F, 0.0234375F, 0.5078125F,
            2.0078125F, 0.0390625F, 0.5078125F,
            2.0078125F, 0.0546875F, 0.5078125F,
            2.0234375F, 0.0703125F, 0.5078125F,
            2.0390625F, 0.0859375F, 0.5078125F,
            2.0546875F, 0.1015625F, 0.5078125F,
            2.0703125F, 0.1171875F, 0.5078125F,
        ];

        _ = RadianceImages.Decode(source, pixels, cancellationToken);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Uses the high digit of an old run count after a zero low digit.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeLegacyRepeatDigitsRepeatsPreviousPixel(CancellationToken cancellationToken)
    {
        const int RepeatWidth = 258;
        const float RepeatRed = 4.015625F;
        var source = Fixture("-Y 1 +X 258", [0x80, 0x40, 0x20, 0x83, 1, 1, 1, 0, 1, 1, 1, 1, 0xFF, 0xFF, 0xFF, 0]);
        var pixels = new float[RepeatWidth * PixelSamples];

        _ = RadianceImages.Decode(source, pixels, cancellationToken);
        for (var pixel = 0; pixel < RepeatWidth - 1; pixel++)
        {
            await Assert.That(pixels[pixel * PixelSamples]).IsEqualTo(RepeatRed);
        }

        await Assert.That(pixels[^PixelSamples]).IsEqualTo(0F);
    }

    /// <summary>Accepts the RGBE signature alias, CRLF and a header without FORMAT.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSizeLegacyHeaderReturnsDimensions(CancellationToken cancellationToken)
    {
        var size = RadianceImages.GetSize("#?RGBE\r\nEXPOSURE=2\r\n\r\n+X\t1 -Y 1 \r\n"u8, cancellationToken);
        await Assert.That(size).IsEqualTo(new(1, 1));
    }

    /// <summary>Rejects invalid sizes and resolution strings before decoding.</summary>
    /// <param name="resolution">The malformed resolution string.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("-Y 2 -Y 3")]
    [Arguments("-Y 0 +X 3")]
    [Arguments("-Y 1+X 3")]
    [Arguments("-Y 1 +X 2147483648")]
    [Arguments("-Y 1 +X 3 junk")]
    public async Task GetSizeInvalidResolutionThrows(string resolution, CancellationToken cancellationToken)
    {
        var source = Fixture(resolution, []);
        await Assert.That(() => RadianceImages.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a damaged scanline without reading beyond its input or output.</summary>
    /// <param name="payload">The malformed scanline bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("02020007")]
    [Arguments("0202000800")]
    [Arguments("0202000889FF")]
    [Arguments("0202000888")]
    [Arguments("0202000808FF")]
    [Arguments("01010108")]
    [Arguments("8000008801010108")]
    [Arguments("800000880101010001010100010101000101010001010100")]
    [Arguments("800000")]
    public async Task DecodeInvalidScanlineThrows(string payload, CancellationToken cancellationToken)
    {
        var source = Fixture(SingleScanlineResolution, Convert.FromHexString(payload));
        var pixels = new float[SampleCount];
        await Assert.That(() => RadianceImages.Decode(source, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects images whose dimensions would overflow the packed output size.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeUnrepresentableOutputThrows(CancellationToken cancellationToken)
    {
        var source = Fixture("-Y 2147483647 +X 2147483647", []);
        await Assert.That(() => RadianceImages.Decode(source, [], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Distinguishes an insufficient caller buffer from a damaged file.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeShortDestinationThrows(CancellationToken cancellationToken)
    {
        var source = Fixture("-Y 1 +X 1", [0x80, 0, 0, 0x88]);
        await Assert.That(() => RadianceImages.Decode(source, [], cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Honors pre-cancellation before reading the file header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeCancelledThrows()
    {
        var cancellationToken = new CancellationToken(canceled: true);
        await Assert.That(() => RadianceImages.Decode([], [], cancellationToken)).Throws<OperationCanceledException>();
    }

    /// <summary>Bounds decoder behavior under deterministic single-bit mutations of the header and scanline.</summary>
    /// <param name="planar">Whether to mutate a planar rather than a legacy scanline.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeSingleBitMutationsRespectsOutputBounds(bool planar, CancellationToken cancellationToken)
    {
        const float GuardSample = -1F;
        var guardBits = BitConverter.SingleToInt32Bits(GuardSample);
        var source = Fixture(SingleScanlineResolution, planar ? PlanarPayload : [0x80, 0, 0, 0x88, 1, 1, 1, 0x07]);
        var destination = new float[SampleCount + 1];
        var rejected = 0;
        var accepted = 0;
        var boundsIntact = true;
        foreach (var mask in MutationMasks)
        {
            for (var index = 0; index < source.Length; index++)
            {
                source[index] ^= mask;
                destination[^1] = GuardSample;
                if (TryDecodeMutation(source, destination, cancellationToken))
                {
                    accepted++;
                }
                else
                {
                    rejected++;
                }

                boundsIntact &= BitConverter.SingleToInt32Bits(destination[^1]) == guardBits;
                source[index] ^= mask;
            }
        }

        await Assert.That(boundsIntact).IsTrue();
        await Assert.That(accepted).IsGreaterThan(0);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Accepts a decoded mutation or an expected format or buffer error.</summary>
    /// <param name="source">The mutated file.</param>
    /// <param name="destination">The guarded sample buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether decoding succeeded.</returns>
    private static bool TryDecodeMutation(byte[] source, float[] destination, CancellationToken cancellationToken)
    {
        try
        {
            _ = RadianceImages.Decode(source, destination, cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentException { ParamName: "destination" })
        {
            return false;
        }
    }

    /// <summary>Builds a file around a small specification-derived scanline payload.</summary>
    /// <param name="resolution">The file's resolution line.</param>
    /// <param name="payload">The encoded scanline records.</param>
    /// <returns>The complete file.</returns>
    private static byte[] Fixture(string resolution, ReadOnlySpan<byte> payload)
    {
        var header = Encoding.ASCII.GetBytes($"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n{resolution}\n");
        return [.. header, .. payload];
    }
}
