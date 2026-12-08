// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks Windows cursor frames against icotool and exercises corrupt directory entries.</summary>
public sealed class CursorImagesTests
{
    /// <summary>A CUR with 16×16 and 64×32 DIB frames with hotspot (3, 5).</summary>
    private const string DibFile = "image-frames.cur";

    /// <summary>A 256×256 PNG-compressed CUR with hotspot (11, 13).</summary>
    private const string PngFile = "image-png.cur";

    /// <summary>Gets a BGRA cursor whose only nonzero alpha sample follows the first SIMD block.</summary>
    private static ReadOnlySpan<byte> BlueGreenRedAlphaTailCursor =>
    [

        // Directory header and entry: a single 5x1 frame with a 64-byte payload at offset 22.
        0x00, 0x00, 0x02, 0x00, 0x01, 0x00,
        0x05, 0x01, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00,
        0x40, 0x00, 0x00, 0x00, 0x16, 0x00, 0x00, 0x00,

        // BITMAPINFOHEADER: stored height 2 includes the mask; width 5, 32 bits per pixel.
        0x28, 0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00,
        0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 0x20, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,

        // BGRA pixels and a mask that would otherwise hide every pixel.
        0x01, 0x02, 0x03, 0x00, 0x11, 0x12, 0x13, 0x00,
        0x21, 0x22, 0x23, 0x00, 0x31, 0x32, 0x33, 0x00,
        0x41, 0x42, 0x43, 0x50, 0xF8, 0x00, 0x00, 0x00
    ];

    /// <summary>Verifies the per-frame dimensions, hotspot and exact RGBA pixels.</summary>
    /// <param name="file">The independently encoded cursor.</param>
    /// <param name="index">The zero-based frame index.</param>
    /// <param name="width">The reference frame width.</param>
    /// <param name="height">The reference frame height.</param>
    /// <param name="x">The encoded horizontal hotspot.</param>
    /// <param name="y">The encoded vertical hotspot.</param>
    /// <param name="cancellationToken">Cancels test I/O and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(DibFile, 0, 16, 16, 3, 5)]
    [Arguments(DibFile, 1, 64, 32, 3, 5)]
    [Arguments(PngFile, 0, 256, 256, 11, 13)]
    public async Task Decode_ReferenceFrames_MatchesPixelsAndHotspot(string file, int index, int width, int height, int x, int y, CancellationToken cancellationToken)
    {
        var path = Fixture(file);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var referenceIndex = (index + 1).ToString(CultureInfo.InvariantCulture);
        var checksum = await File.ReadAllTextAsync($"{path}.{referenceIndex}.sha256", cancellationToken);
        var frame = new CursorFrame(new ImageSize(width, height), x, y);
        var output = new byte[frame.Size.RedGreenBlueAlphaByteCount];

        await Assert.That(CursorImages.GetFrameInformation(source, index, cancellationToken)).IsEqualTo(frame);
        await Assert.That(CursorImages.Decode(source, index, output, cancellationToken)).IsEqualTo(frame);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(checksum.Trim());
    }

    /// <summary>Verifies that generic image decoding chooses the frame with the most pixels.</summary>
    /// <param name="cancellationToken">Cancels test I/O and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MultiFrameCursor_SelectsLargestFrame(CancellationToken cancellationToken)
    {
        const int FrameCount = 2;
        var source = await File.ReadAllBytesAsync(Fixture(DibFile), cancellationToken);
        var count = CursorImages.GetFrameCount(source, cancellationToken);
        var size = CursorImages.GetFrameInformation(source, 1, cancellationToken).Size;
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        _ = CursorImages.Decode(source, 1, expected, cancellationToken);

        await Assert.That(count).IsEqualTo(FrameCount);
        await Assert.That(ImageDecoders.GetSize(source, cancellationToken)).IsEqualTo(size);
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks channel order and alpha precedence when a BGRA row ends in a scalar pixel.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BlueGreenRedAlphaInScalarTail_IgnoresAndMask(CancellationToken cancellationToken)
    {
        byte[] expected =
        [
            0x03, 0x02, 0x01, 0x00, 0x13, 0x12, 0x11, 0x00,
            0x23, 0x22, 0x21, 0x00, 0x33, 0x32, 0x31, 0x00,
            0x43, 0x42, 0x41, 0x50
        ];
        var output = new byte[expected.Length];
        _ = CursorImages.Decode(BlueGreenRedAlphaTailCursor.ToArray(), 0, output, cancellationToken);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects a cursor whose image points beyond the end of the file.</summary>
    /// <param name="cancellationToken">Cancels test I/O and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFrameInformation_OffsetOutsideFile_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int FirstOffset = 18;
        var source = await File.ReadAllBytesAsync(Fixture(DibFile), cancellationToken);
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(FirstOffset), uint.MaxValue);
        await Assert.That(() => CursorImages.GetFrameInformation(source, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a cursor whose hotspot lies outside the bitmap.</summary>
    /// <param name="cancellationToken">Cancels test I/O and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFrameInformation_HotspotOutsideFrame_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int FirstHotspotX = 10;
        var source = await File.ReadAllBytesAsync(Fixture(DibFile), cancellationToken);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(FirstHotspotX), ushort.MaxValue);
        await Assert.That(() => CursorImages.GetFrameInformation(source, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a directory height that disagrees with the embedded PNG.</summary>
    /// <param name="cancellationToken">Cancels test I/O and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFrameInformation_PngHeightDiffersFromDirectory_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int DirectoryHeightOffset = 7;
        const byte InvalidHeight = 32;
        var source = await File.ReadAllBytesAsync(Fixture(PngFile), cancellationToken);
        source[DirectoryHeightOffset] = InvalidHeight;
        await Assert.That(() => CursorImages.GetFrameInformation(source, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that fixed-seed CUR mutations decode consistently or fail as invalid data.</summary>
    /// <param name="file">The independently encoded cursor to mutate.</param>
    /// <param name="index">The frame to decode within the cursor.</param>
    /// <param name="cancellationToken">Cancels test I/O and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(DibFile, 0)]
    [Arguments(DibFile, 1)]
    [Arguments(PngFile, 0)]
    public async Task Decode_SeededMutations_RejectsInvalidDataOrMatchesFrameInformation(string file, int index, CancellationToken cancellationToken)
    {
        const int Seed = 31_949;
        const int Iterations = 128;
        const int TargetedBytes = 96;
        const int BitsPerByte = 8;
        const int MaximumDimension = 256;
        var source = await File.ReadAllBytesAsync(Fixture(file), cancellationToken);
        var mutated = new byte[source.Length];
        var output = new byte[new ImageSize(MaximumDimension, MaximumDimension).RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        for (var trial = 0; trial < Iterations; trial++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source.AsSpan().CopyTo(mutated);
            var limit = (trial & 1) == 0 ? Math.Min(TargetedBytes, source.Length) : source.Length;
            var offset = random.Next(limit);
            mutated[offset] ^= (byte)(1 << random.Next(BitsPerByte));

            CursorFrame frame;
            try
            {
                frame = CursorImages.Decode(mutated, index, output, cancellationToken);
            }
            catch (InvalidDataException)
            {
                continue;
            }
            catch (ArgumentOutOfRangeException) when (index != 0 && CursorImages.GetFrameCount(mutated, cancellationToken) <= index)
            {
                continue;
            }

            await Assert.That(frame).IsEqualTo(CursorImages.GetFrameInformation(mutated, index, cancellationToken));
        }
    }

    /// <summary>Finds a cursor fixture copied beside the test assembly.</summary>
    /// <param name="name">The fixture name.</param>
    /// <returns>The absolute path to the fixture.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
