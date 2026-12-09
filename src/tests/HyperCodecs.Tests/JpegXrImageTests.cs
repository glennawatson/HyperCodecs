// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XR reader through the public still-image API.</summary>
public sealed class JpegXrImageTests
{
    /// <summary>The spatial grayscale fixture with only average coefficients.</summary>
    private const string GrayAverage = "image-jpeg-xr-gray-dc.jxr";

    /// <summary>The indexed RGB fixture with only average coefficients.</summary>
    private const string ColorAverage = "image-jpeg-xr-color-dc.jxr";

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

    /// <summary>The width and height of one macroblock.</summary>
    private const int MacroblockEdge = 16;

    /// <summary>The number of entries in the directory without a separate alpha stream.</summary>
    private const int BasicEntries = 5;

    /// <summary>The number of entries in the directory with a separate alpha stream.</summary>
    private const int AlphaEntries = 7;

    /// <summary>The byte element type.</summary>
    private const ushort ByteType = 1;

    /// <summary>The 32-bit element type.</summary>
    private const ushort LongType = 4;

    /// <summary>The pixel format tag.</summary>
    private const ushort FormatTag = 0xBC01;

    /// <summary>The width tag.</summary>
    private const ushort WidthTag = 0xBC80;

    /// <summary>The height tag.</summary>
    private const ushort HeightTag = 0xBC81;

    /// <summary>The image offset tag.</summary>
    private const ushort ImageOffsetTag = 0xBCC0;

    /// <summary>The image length tag.</summary>
    private const ushort ImageLengthTag = 0xBCC1;

    /// <summary>The alpha offset tag.</summary>
    private const ushort AlphaOffsetTag = 0xBCC2;

    /// <summary>The alpha length tag.</summary>
    private const ushort AlphaLengthTag = 0xBCC3;

    /// <summary>The byte offset of alpha within an RGBA pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The byte containing the orientation flags, relative to the codestream start.</summary>
    private const int CodestreamDisplayFlags = 9;

    /// <summary>The orientation bit that requests a 90-degree clockwise rotation of the fixture.</summary>
    private const byte ClockwiseRotation = 0x20;

    /// <summary>The pixel format identifier of packed red-first color samples.</summary>
    private static readonly Guid RedGreenBlue = new("6fddc324-4e03-4bfe-b185-3d77768dc90d");

    /// <summary>The color of the generated image.</summary>
    private static readonly byte[] PlainColour = [200, 60, 30];

    /// <summary>Gets the marker used to locate the raw codestream within a wrapped fixture.</summary>
    private static ReadOnlySpan<byte> CodestreamSignature => "WMPHOTO\0"u8;

    /// <summary>Matches the packed output of the reference JPEG XR decoder, including cropped edge blocks.</summary>
    /// <param name="file">The file from the reference JPEG XR encoder.</param>
    /// <param name="width">The visible width before padding.</param>
    /// <param name="height">The visible height before padding.</param>
    /// <param name="cancellationToken">Cancels fixture reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(GrayAverage, GrayWidth, GrayHeight)]
    [Arguments(ColorAverage, ColorWidth, ColorHeight)]
    public async Task Decode_ConstantCoefficientsOnly_MatchesReference(string file, int width, int height, CancellationToken cancellationToken)
    {
        var path = Fixture(file);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expectedHash = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var expectedSize = new ImageSize(width, height);
        var destination = new byte[expectedSize.RedGreenBlueAlphaByteCount];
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
        var source = await File.ReadAllBytesAsync(Fixture(GrayAverage), cancellationToken);
        var offset = source.AsSpan().IndexOf(CodestreamSignature);
        var size = new ImageSize(GrayWidth, GrayHeight);
        var wrapped = new byte[size.RedGreenBlueAlphaByteCount];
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
        var source = await File.ReadAllBytesAsync(Fixture(GrayAverage), cancellationToken);
        var offset = source.AsSpan().IndexOf(CodestreamSignature);
        var size = new ImageSize(GrayWidth, GrayHeight);
        var rotatedSize = new ImageSize(GrayHeight, GrayWidth);
        var original = new byte[size.RedGreenBlueAlphaByteCount];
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
        var output = new byte[size.RedGreenBlueAlphaByteCount];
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
        var source = await File.ReadAllBytesAsync(Fixture(GrayAverage), cancellationToken);
        var destination = new byte[new ImageSize(GrayWidth, GrayHeight).RedGreenBlueAlphaByteCount];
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
        var source = await File.ReadAllBytesAsync(Fixture(GrayAverage), cancellationToken);
        var size = new ImageSize(GrayWidth, GrayHeight);
        var destination = new byte[size.RedGreenBlueAlphaByteCount + 1];
        var mutated = new byte[source.Length];
        var random = new SeededRandom(Seed);
        for (var index = 0; index < Mutations; index++)
        {
            source.CopyTo(mutated, 0);
            mutated[random.Next(signatureLength, mutated.Length)] ^= (byte)(1 << random.Next(bitsPerByte));
            var decoded = TryDecode(mutated, destination.AsMemory(0, destination.Length - 1), cancellationToken);
            if (decoded is { } actual)
            {
                await Assert.That(actual.RedGreenBlueAlphaByteCount).IsEqualTo(size.RedGreenBlueAlphaByteCount);
                await Assert.That(HasOpaquePixels(destination.AsSpan(0, size.RedGreenBlueAlphaByteCount))).IsTrue();
            }

            await Assert.That(destination[^1]).IsEqualTo((byte)0);
        }
    }

    /// <summary>Checks the container pixel format against the codestream colour format.</summary>
    /// <param name="gray">Whether the codestream is grayscale.</param>
    /// <param name="format">The container pixel format identifier.</param>
    /// <param name="supported">Whether the pair decodes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, "6fddc324-4e03-4bfe-b185-3d77768dc908", true)]
    [Arguments(true, "6fddc324-4e03-4bfe-b185-3d77768dc90d", false)]
    [Arguments(false, "6fddc324-4e03-4bfe-b185-3d77768dc90d", true)]
    [Arguments(false, "6fddc324-4e03-4bfe-b185-3d77768dc90c", true)]
    [Arguments(false, "6fddc324-4e03-4bfe-b185-3d77768dc90e", true)]
    [Arguments(false, "6fddc324-4e03-4bfe-b185-3d77768dc908", false)]
    [Arguments(false, "6fddc324-4e03-4bfe-b185-3d77768dc90f", false)]
    public async Task Decode_WrappedPixelFormat_MustMatchTheColourFormat(bool gray, string format, bool supported, CancellationToken cancellationToken)
    {
        var size = gray ? new ImageSize(GrayWidth, GrayHeight) : new ImageSize(MacroblockEdge, MacroblockEdge);
        byte[] raw;
        if (gray)
        {
            var fixture = await File.ReadAllBytesAsync(Fixture(GrayAverage), cancellationToken);
            raw = fixture[fixture.AsSpan().IndexOf(CodestreamSignature)..];
        }
        else
        {
            var file = JpegXrTestImages.Encode(size, PlainColour);
            raw = file[JpegXrTestImages.CodestreamOffset(file)..];
        }

        var dataOffset = (uint)JpegXrTestContainer.DataOffset(BasicEntries);
        JpegXrDirectoryEntry[] entries =
        [
            new(FormatTag, ByteType, JpegXrTestContainer.FormatBytes, JpegXrTestContainer.FormatOffset),
            new(WidthTag, LongType, 1, (uint)size.Width),
            new(HeightTag, LongType, 1, (uint)size.Height),
            new(ImageOffsetTag, LongType, 1, dataOffset),
            new(ImageLengthTag, LongType, 1, (uint)raw.Length),
        ];
        var wrapped = JpegXrTestContainer.Build(entries, new Guid(format).ToByteArray(), raw);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        if (supported)
        {
            await Assert.That(ImageDecoders.Decode(wrapped, output, cancellationToken)).IsEqualTo(size);
        }
        else
        {
            await Assert.That(() => ImageDecoders.Decode(wrapped, output, cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Rejects a wrapped image that has a separate alpha stream.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SeparateAlphaStream_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var file = JpegXrTestImages.Encode(new(MacroblockEdge, MacroblockEdge), PlainColour);
        var raw = file[JpegXrTestImages.CodestreamOffset(file)..];
        var dataOffset = (uint)JpegXrTestContainer.DataOffset(AlphaEntries);
        JpegXrDirectoryEntry[] entries =
        [
            new(FormatTag, ByteType, JpegXrTestContainer.FormatBytes, JpegXrTestContainer.FormatOffset),
            new(WidthTag, LongType, 1, MacroblockEdge),
            new(HeightTag, LongType, 1, MacroblockEdge),
            new(ImageOffsetTag, LongType, 1, dataOffset),
            new(ImageLengthTag, LongType, 1, (uint)raw.Length),
            new(AlphaOffsetTag, LongType, 1, dataOffset),
            new(AlphaLengthTag, LongType, 1, (uint)raw.Length),
        ];
        var wrapped = JpegXrTestContainer.Build(entries, RedGreenBlue.ToByteArray(), raw);
        var output = new byte[new ImageSize(MacroblockEdge, MacroblockEdge).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(wrapped, output, cancellationToken)).Throws<NotSupportedException>();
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
