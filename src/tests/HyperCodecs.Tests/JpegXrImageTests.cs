// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XR reader through the public still-image API.</summary>
public sealed class JpegXrImageTests
{
    /// <summary>The spatial grayscale fixture with only DC coefficients.</summary>
    private const string GrayDc = "image-jpeg-xr-gray-dc.jxr";

    /// <summary>The indexed RGB fixture with only DC coefficients.</summary>
    private const string ColorDc = "image-jpeg-xr-color-dc.jxr";

    /// <summary>The grayscale fixture that requires all frequency bands.</summary>
    private const string GrayFull = "image-jpeg-xr-gray-full.jxr";

    /// <summary>The visible width shared by both grayscale fixtures.</summary>
    private const int GrayWidth = 37;

    /// <summary>The visible height shared by both grayscale fixtures.</summary>
    private const int GrayHeight = 35;

    /// <summary>The visible width of the indexed color fixture.</summary>
    private const int ColorWidth = 513;

    /// <summary>The visible height of the indexed color fixture.</summary>
    private const int ColorHeight = 257;

    /// <summary>The number of individual bit mutations to decode.</summary>
    private const int Mutations = 256;

    /// <summary>The reproducible seed for selecting bits to mutate.</summary>
    private const int Seed = 0x4A5852;

    /// <summary>The byte offset of alpha within an RGBA pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The byte containing the orientation flags, relative to the codestream start.</summary>
    private const int CodestreamDisplayFlags = 9;

    /// <summary>The orientation bit that requests a 90-degree clockwise rotation of the fixture.</summary>
    private const byte ClockwiseRotation = 0x20;

    /// <summary>Gets the marker used to locate the raw codestream within a wrapped fixture.</summary>
    private static ReadOnlySpan<byte> CodestreamSignature => "WMPHOTO\0"u8;

    /// <summary>Matches the packed output of the reference JPEG XR decoder, including cropped edge blocks.</summary>
    /// <param name="file">The file from the reference JPEG XR encoder.</param>
    /// <param name="width">The visible width before padding.</param>
    /// <param name="height">The visible height before padding.</param>
    /// <param name="cancellationToken">Cancels fixture reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(GrayDc, GrayWidth, GrayHeight)]
    [Arguments(ColorDc, ColorWidth, ColorHeight)]
    public async Task Decode_ConstantCoefficientsOnly_MatchesReference(string file, int width, int height, CancellationToken cancellationToken)
    {
        var path = Fixture(file);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expectedHash = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var expectedSize = new ImageSize(width, height);
        var destination = new byte[expectedSize.RgbaByteCount];
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var decoded = ImageDecoders.Decode(source, destination, cancellationToken);
        await Assert.That(size).IsEqualTo(expectedSize);
        await Assert.That(decoded).IsEqualTo(expectedSize);
        await Assert.That(Convert.ToHexStringLower(SHA256.HashData(destination))).IsEqualTo(expectedHash.Trim());
    }

    /// <summary>Confirms that a raw JPEG XR codestream and its wrapped file decode to the same bytes.</summary>
    /// <param name="cancellationToken">Cancels the fixture read and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RawCodestream_MatchesWrapper(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(GrayDc), cancellationToken);
        var offset = source.AsSpan().IndexOf(CodestreamSignature);
        var size = new ImageSize(GrayWidth, GrayHeight);
        var wrapped = new byte[size.RgbaByteCount];
        var raw = new byte[wrapped.Length];
        await Assert.That(offset).IsGreaterThan(0);
        await Assert.That(ImageDecoders.GetSize(source.AsSpan(offset), cancellationToken)).IsEqualTo(size);
        await Assert.That(ImageDecoders.Decode(source, wrapped, cancellationToken)).IsEqualTo(size);
        await Assert.That(ImageDecoders.Decode(source.AsMemory(offset), raw, cancellationToken)).IsEqualTo(size);
        await Assert.That(raw.AsSpan().SequenceEqual(wrapped)).IsTrue();
    }

    /// <summary>Maps the stored samples and dimensions to a clockwise-rotated output raster.</summary>
    /// <param name="cancellationToken">Cancels the fixture read and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RawClockwiseRotation_TransformsPixels(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(GrayDc), cancellationToken);
        var offset = source.AsSpan().IndexOf(CodestreamSignature);
        var size = new ImageSize(GrayWidth, GrayHeight);
        var rotatedSize = new ImageSize(GrayHeight, GrayWidth);
        var original = new byte[size.RgbaByteCount];
        var rotated = new byte[original.Length];
        await Assert.That(offset).IsGreaterThan(0);
        await Assert.That(ImageDecoders.Decode(source, original, cancellationToken)).IsEqualTo(size);
        source[offset + CodestreamDisplayFlags] |= ClockwiseRotation;
        await Assert.That(ImageDecoders.GetSize(source.AsSpan(offset), cancellationToken)).IsEqualTo(rotatedSize);
        await Assert.That(ImageDecoders.Decode(source.AsMemory(offset), rotated, cancellationToken)).IsEqualTo(rotatedSize);
        await Assert.That(IsClockwiseRotation(original, rotated, size)).IsTrue();
    }

    /// <summary>Reports dimensions even when the LP and HP reconstruction paths are not supported.</summary>
    /// <param name="cancellationToken">Cancels the fixture read and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AllBands_RejectsUnsupportedReconstruction(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(GrayFull), cancellationToken);
        var size = new ImageSize(GrayWidth, GrayHeight);
        var output = new byte[size.RgbaByteCount];
        await Assert.That(ImageDecoders.GetSize(source, cancellationToken)).IsEqualTo(size);
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects every truncated prefix of a valid wrapped image.</summary>
    /// <param name="cancellationToken">Cancels the fixture read and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedFixture_RejectsEveryRecognizedPrefix(CancellationToken cancellationToken)
    {
        const int signatureLength = 3;
        var source = await File.ReadAllBytesAsync(Fixture(GrayDc), cancellationToken);
        var destination = new byte[new ImageSize(GrayWidth, GrayHeight).RgbaByteCount];
        for (var length = signatureLength; length < source.Length; length++)
        {
            await Assert.That(() => ImageDecoders.Decode(source.AsMemory(0, length), destination, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Exercises bounded one-bit corruptions of directory entries, headers and entropy packets.</summary>
    /// <param name="cancellationToken">Cancels the fixture read and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SeededMutations_RejectsOrProducesBoundedOpaquePixels(CancellationToken cancellationToken)
    {
        const int signatureLength = 3;
        const int bitsPerByte = 8;
        var source = await File.ReadAllBytesAsync(Fixture(GrayDc), cancellationToken);
        var size = new ImageSize(GrayWidth, GrayHeight);
        var destination = new byte[size.RgbaByteCount + 1];
        var mutated = new byte[source.Length];
        var random = new SeededRandom(Seed);
        for (var index = 0; index < Mutations; index++)
        {
            source.CopyTo(mutated, 0);
            mutated[random.Next(signatureLength, mutated.Length)] ^= (byte)(1 << random.Next(bitsPerByte));
            var decoded = TryDecode(mutated, destination.AsMemory(0, destination.Length - 1), cancellationToken);
            if (decoded is { } actual)
            {
                await Assert.That(actual.RgbaByteCount).IsEqualTo(size.RgbaByteCount);
                await Assert.That(HasOpaquePixels(destination.AsSpan(0, size.RgbaByteCount))).IsTrue();
            }

            await Assert.That(destination[^1]).IsEqualTo((byte)0);
        }
    }

    /// <summary>Checks the alpha byte of every pixel in a packed raster.</summary>
    /// <param name="data">The packed RGBA pixels, excluding the destination sentinel.</param>
    /// <returns>Whether every alpha value is fully opaque.</returns>
    private static bool HasOpaquePixels(ReadOnlySpan<byte> data)
    {
        for (var offset = AlphaOffset; offset < data.Length; offset += ImageSize.PixelBytes)
        {
            if (data[offset] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares each pixel with its expected location after a clockwise quarter-turn.</summary>
    /// <param name="original">The unrotated RGBA raster.</param>
    /// <param name="rotated">The decoded oriented RGBA raster.</param>
    /// <param name="size">The dimensions before rotation.</param>
    /// <returns>Whether the oriented raster is the expected rotation.</returns>
    private static bool IsClockwiseRotation(ReadOnlySpan<byte> original, ReadOnlySpan<byte> rotated, ImageSize size)
    {
        var (width, height) = size;
        for (var offset = 0; offset < original.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = offset / ImageSize.PixelBytes;
            var rotatedOffset = (((pixel % width) * height) + height - 1 - (pixel / width)) * ImageSize.PixelBytes;
            if (!original.Slice(offset, ImageSize.PixelBytes).SequenceEqual(rotated.Slice(rotatedOffset, ImageSize.PixelBytes)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Allows documented failures from mutated input without hiding unexpected errors.</summary>
    /// <param name="data">The mutated bytes.</param>
    /// <param name="destination">The bounded output region.</param>
    /// <param name="cancellationToken">Cancels decode.</param>
    /// <returns>The decoded size, or null for rejected input.</returns>
    private static ImageSize? TryDecode(byte[] data, Memory<byte> destination, CancellationToken cancellationToken)
    {
        try
        {
            return ImageDecoders.Decode(data, destination.Span, cancellationToken);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Finds an input copied beside the test assembly.</summary>
    /// <param name="file">The fixture filename.</param>
    /// <returns>The full path of the fixture.</returns>
    private static string Fixture(string file) => Path.Combine(AppContext.BaseDirectory, "Fixtures", file);
}
