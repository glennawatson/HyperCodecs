// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks Windows icon decoding against pixels passed to icoutils and ImageMagick.</summary>
public class IcoImagesTests
{
    /// <summary>The file with monochrome, alpha DIB and PNG representations.</summary>
    private const string FixtureName = "image-mixed.ico";

    /// <summary>The fixture directory copied beside the test assembly.</summary>
    private const string FixtureDirectory = "Fixtures";

    /// <summary>The dimension of both bitmap representations.</summary>
    private const int DibDimension = 32;

    /// <summary>The dimension of the PNG representation, encoded as zero in the ICO directory.</summary>
    private const int PngDimension = 256;

    /// <summary>The zero-based index of the PNG entry.</summary>
    private const int PngIndex = 2;

    /// <summary>The offset of the directory entry count.</summary>
    private const int CountOffset = 4;

    /// <summary>The offset of the first directory entry's image pointer.</summary>
    private const int FirstImageOffset = 18;

    /// <summary>The size of each directory entry in bytes.</summary>
    private const int EntryLength = 16;

    /// <summary>The byte length of the fixed icon header.</summary>
    private const int DirectoryHeaderLength = CountOffset + sizeof(ushort);

    /// <summary>The number of deterministic inputs exercised by each fuzz test.</summary>
    private const int FuzzCases = 64;

    /// <summary>Verifies that directory order exposes every representation and preserves RGBA values.</summary>
    /// <param name="index">The zero-based directory index.</param>
    /// <param name="dimension">The expected width and height.</param>
    /// <param name="token">Cancels fixture IO or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, DibDimension)]
    [Arguments(1, DibDimension)]
    [Arguments(PngIndex, PngDimension)]
    public async Task Decode_IndexedImage_MatchesExpectedPixels(int index, int dimension, CancellationToken token)
    {
        var path = Path.Combine(AppContext.BaseDirectory, FixtureDirectory, FixtureName);
        var source = await File.ReadAllBytesAsync(path, token);
        var hashes = await File.ReadAllLinesAsync($"{path}.sha256", token);
        var expectedSize = new ImageSize(dimension, dimension);
        var output = new byte[expectedSize.RedGreenBlueAlphaByteCount + 1];
        const int expectedCount = PngIndex + 1;

        await Assert.That(IcoImages.GetImageCount(source, token)).IsEqualTo(expectedCount);
        await Assert.That(IcoImages.GetSize(source, index, token)).IsEqualTo(expectedSize);
        await Assert.That(IcoImages.Decode(source, index, output, token)).IsEqualTo(expectedSize);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output.AsSpan(0, expectedSize.RedGreenBlueAlphaByteCount)))).IsEqualTo(hashes[index]);
        await Assert.That(output[^1]).IsEqualTo((byte)0);
    }

    /// <summary>Verifies that auto-detection chooses the largest image, not the first entry.</summary>
    /// <param name="token">Cancels fixture IO or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LargestImage_IsSelectedByImageDecoders(CancellationToken token)
    {
        var path = Path.Combine(AppContext.BaseDirectory, FixtureDirectory, FixtureName);
        var source = await File.ReadAllBytesAsync(path, token);
        var hashes = await File.ReadAllLinesAsync($"{path}.sha256", token);
        var expectedSize = new ImageSize(PngDimension, PngDimension);
        var output = new byte[expectedSize.RedGreenBlueAlphaByteCount];

        await Assert.That(ImageDecoders.GetSize(source, token)).IsEqualTo(expectedSize);
        await Assert.That(ImageDecoders.Decode(source, output, token)).IsEqualTo(expectedSize);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(hashes[PngIndex]);
    }

    /// <summary>Verifies that a same-size bitmap with greater bit depth wins auto-selection.</summary>
    /// <param name="token">Cancels fixture IO or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SameSizeImages_PrefersHigherBitDepth(CancellationToken token)
    {
        var path = Path.Combine(AppContext.BaseDirectory, FixtureDirectory, FixtureName);
        var source = await File.ReadAllBytesAsync(path, token);
        var hashes = await File.ReadAllLinesAsync($"{path}.sha256", token);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(CountOffset), PngIndex);
        var expectedSize = new ImageSize(DibDimension, DibDimension);
        var output = new byte[expectedSize.RedGreenBlueAlphaByteCount];

        await Assert.That(ImageDecoders.Decode(source, output, token)).IsEqualTo(expectedSize);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(hashes[1]);
    }

    /// <summary>Verifies that an entry cannot point outside the encoded data.</summary>
    /// <param name="token">Cancels fixture IO or parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_OutOfFilePayload_ThrowsInvalidData(CancellationToken token)
    {
        var source = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, FixtureDirectory, FixtureName), token);
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(FirstImageOffset), uint.MaxValue);

        await Assert.That(() => IcoImages.GetSize(source, 0, token)).Throws<InvalidDataException>();
    }

    /// <summary>Verifies that inconsistent directory and PNG dimensions are not accepted.</summary>
    /// <param name="token">Cancels fixture IO or parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_PngWidthDiffersFromDirectory_ThrowsInvalidData(CancellationToken token)
    {
        var source = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, FixtureDirectory, FixtureName), token);
        source[DirectoryHeaderLength + (PngIndex * EntryLength)] = 1;

        await Assert.That(() => IcoImages.GetSize(source, PngIndex, token)).Throws<InvalidDataException>();
    }

    /// <summary>Verifies that the directory index is checked before reading the payload.</summary>
    /// <param name="token">Cancels fixture IO or parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_IndexAfterDirectory_ThrowsArgumentOutOfRange(CancellationToken token)
    {
        var source = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, FixtureDirectory, FixtureName), token);

        await Assert.That(() => IcoImages.GetSize(source, PngIndex + 1, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies that the decoder checks destination capacity before writing pixels.</summary>
    /// <param name="token">Cancels fixture IO or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortDestination_ThrowsArgumentException(CancellationToken token)
    {
        var source = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, FixtureDirectory, FixtureName), token);
        var size = new ImageSize(DibDimension, DibDimension);
        var output = new byte[size.RedGreenBlueAlphaByteCount - 1];

        await Assert.That(() => IcoImages.Decode(source, 0, output, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies that truncated directory tables and image payloads fail with an invalid-data error.</summary>
    /// <param name="token">Cancels fixture IO or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncationFuzz_RejectsShortFiles(CancellationToken token)
    {
        var source = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, FixtureDirectory, FixtureName), token);
        var size = new ImageSize(PngDimension, PngDimension);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var available = source.Length - DirectoryHeaderLength;
        for (var iteration = 0; iteration < FuzzCases; iteration++)
        {
            var length = DirectoryHeaderLength + ((available * iteration) / FuzzCases);
            await Assert.That(() => ImageDecoders.Decode(source.AsMemory(0, length), output, token)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Verifies that mutations in a DIB header, palette and rows cannot write beyond the selected image.</summary>
    /// <param name="token">Cancels fixture IO or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DibBitFlipFuzz_BoundsOutput(CancellationToken token)
    {
        const int MutationStride = 37;
        const int BitsPerByte = 8;
        const byte Sentinel = 0xA5;
        var source = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, FixtureDirectory, FixtureName), token);
        var mutated = new byte[source.Length];
        var payloadOffset = BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(FirstImageOffset));
        var payloadLength = BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(FirstImageOffset - sizeof(uint)));
        var expected = new ImageSize(DibDimension, DibDimension);
        var output = new byte[expected.RedGreenBlueAlphaByteCount + 1];
        output[^1] = Sentinel;
        var decoded = 0;
        for (var iteration = 0; iteration < FuzzCases; iteration++)
        {
            source.CopyTo(mutated, 0);
            var index = payloadOffset + ((iteration * MutationStride) % payloadLength);
            mutated[index] ^= (byte)(1 << (iteration % BitsPerByte));
            ImageSize actual;
            try
            {
                actual = IcoImages.Decode(mutated, 0, output, token);
            }
            catch (InvalidDataException)
            {
                continue;
            }

            await Assert.That(actual).IsEqualTo(expected);
            decoded++;
        }

        await Assert.That(decoded).IsGreaterThan(0);
        await Assert.That(decoded).IsLessThan(FuzzCases);
        await Assert.That(output[^1]).IsEqualTo(Sentinel);
    }

    /// <summary>Verifies that cancelled parsing stops before reading the icon directory.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetImageCount_Cancelled_ThrowsCancellation()
    {
        var token = new CancellationToken(canceled: true);

        await Assert.That(() => IcoImages.GetImageCount(ReadOnlySpan<byte>.Empty, token)).Throws<OperationCanceledException>();
    }
}
