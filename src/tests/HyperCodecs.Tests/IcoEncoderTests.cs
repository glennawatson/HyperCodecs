// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.WindowsIcons;

namespace HyperCodecs.Tests;

/// <summary>Checks the Windows icon wire format and the decoded image independently.</summary>
public sealed class IcoEncoderTests
{
    /// <summary>Both dimensions of the exact wire-format sample.</summary>
    private const int ExactSide = 2;

    /// <summary>The extent that uses a zero dimension byte in the directory.</summary>
    private const int MaximumDimension = 256;

    /// <summary>The first dimension not representable in a directory entry.</summary>
    private const int InvalidDimension = MaximumDimension + 1;

    /// <summary>The width and height limit for the generated images.</summary>
    private const int FuzzDimension = 67;

    /// <summary>The number of generated images per test.</summary>
    private const int FuzzCases = 96;

    /// <summary>The repeatable seed for the CsCheck generator.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>The directory, doubled DIB height, bottom-up BGRA rows, and padded mask rows.</summary>
    private const string ExpectedIconHexadecimal =
        "00000100010002020000010020004000000016000000"
        + "28000000020000000400000001002000000000000000000000000000000000000000000000000000"
        + "030201FF0000000000000000CCBBAA80"
        + "4000000080000000";

    /// <summary>Verifies the exact directory, DIB, BGRA rows and one-bit mask, including transparency.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TwoRowsWithMixedAlpha_WritesExpectedIcon(CancellationToken cancellationToken)
    {
        var redGreenBlueAlpha = Convert.FromHexString("11223300AABBCC80010203FF8899AA00");
        var expected = Convert.FromHexString(ExpectedIconHexadecimal);
        var output = new ArrayBufferWriter<byte>();

        IcoEncoder.Encode(redGreenBlueAlpha, new(ExactSide, ExactSide), output, cancellationToken);

        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that a full SIMD block and its scalar tail write the same wire channel order.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_FivePixelRow_WritesExactColorAndMaskBytes(CancellationToken cancellationToken)
    {
        const int Width = 5;
        const int ColorOffset = 62;
        var redGreenBlueAlpha = Convert.FromHexString("010203001122330122446680102030FF456789FE");
        var expected = Convert.FromHexString("000000003322110166442280302010FF896745FE80000000");
        var output = new ArrayBufferWriter<byte>();

        IcoEncoder.Encode(redGreenBlueAlpha, new(Width, 1), output, cancellationToken);

        await Assert.That(output.WrittenSpan[ColorOffset..].SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the maximum dimensions and the mask fallback for an entirely transparent bitmap.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MaximumTransparentImage_UsesZeroDimensionBytes(CancellationToken cancellationToken)
    {
        const int WidthOffset = 6;
        var size = new ImageSize(MaximumDimension, MaximumDimension);
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < redGreenBlueAlpha.Length; offset += ImageSize.PixelBytes)
        {
            redGreenBlueAlpha[offset] = byte.MaxValue;
        }

        var output = new ArrayBufferWriter<byte>(WindowsIconWriter.GetEncodedByteCount(size, cancellationToken));
        IcoEncoder.Encode(redGreenBlueAlpha, size, output, cancellationToken);

        await Assert.That(output.WrittenSpan[WidthOffset]).IsEqualTo((byte)0);
        await Assert.That(output.WrittenSpan[WidthOffset + 1]).IsEqualTo((byte)0);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(IcoImages.Decode(output.WrittenMemory, 0, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(actual.AsSpan().ContainsAnyExcept((byte)0)).IsFalse();
    }

    /// <summary>Verifies that validation rejects an unrepresentable size before appending anything.</summary>
    /// <param name="width">The invalid image width in pixels.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(InvalidDimension)]
    public async Task Encode_InvalidWidth_LeavesWriterUnchanged(int width, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();

        await Assert.That(() => IcoEncoder.Encode(ReadOnlySpan<byte>.Empty, new(width, 1), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Verifies that cancellation before encoding does not append a header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_Cancelled_LeavesWriterUnchanged()
    {
        var pixels = new byte[ImageSize.PixelBytes];
        var output = new ArrayBufferWriter<byte>();
        var cancellationToken = new CancellationToken(canceled: true);

        await Assert.That(() => IcoEncoder.Encode(pixels, new(1, 1), output, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks generated dimensions and RGBA bytes across scalar tails and mask alignment boundaries.</summary>
    /// <param name="cancellationToken">Cancels all encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedPixels_RoundTripsVisibleColors(CancellationToken cancellationToken)
    {
        var sizes = Gen.Select(Gen.Int[1, FuzzDimension], Gen.Int[1, FuzzDimension], static (width, height) => new ImageSize(width, height));
        var samples = Gen.SelectMany(
            sizes,
            static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount],
            static (size, pixels) => new SampleImage(size, pixels));

        await samples.SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);
    }

    /// <summary>Checks one generated image against its dimensions and canonical transparent colors.</summary>
    /// <param name="sample">The generated image shape and pixels.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(SampleImage sample, CancellationToken cancellationToken)
    {
        var (size, pixels) = sample;
        var expected = pixels.AsSpan().ToArray();
        for (var offset = 0; offset < expected.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = expected.AsSpan(offset, ImageSize.PixelBytes);
            if (pixel[^1] != 0)
            {
                continue;
            }

            pixel.Clear();
        }

        var length = WindowsIconWriter.GetEncodedByteCount(size, cancellationToken);
        var output = new ArrayBufferWriter<byte>(length);
        IcoEncoder.Encode(pixels, size, output, cancellationToken);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(output.WrittenCount).IsEqualTo(length);
        await Assert.That(IcoImages.GetImageCount(output.WrittenSpan, cancellationToken)).IsEqualTo(1);
        await Assert.That(IcoImages.GetSize(output.WrittenSpan, 0, cancellationToken)).IsEqualTo(size);
        await Assert.That(IcoImages.Decode(output.WrittenMemory, 0, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>A generated image for one CsCheck trial.</summary>
    /// <param name="Size">The generated dimensions.</param>
    /// <param name="Pixels">The generated straight-alpha RGBA8 bytes.</param>
    private sealed record SampleImage(ImageSize Size, byte[] Pixels);
}
