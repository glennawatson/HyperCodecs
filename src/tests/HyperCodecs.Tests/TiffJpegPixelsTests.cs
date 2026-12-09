// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks TIFF Technical Note 2 with exact synthetic JPEG components.</summary>
public sealed class TiffJpegPixelsTests
{
    /// <summary>A single baseline discrete cosine transform block on each axis.</summary>
    private const int BlockSide = 8;

    /// <summary>The smallest tile edge permitted by TIFF 6.0.</summary>
    private const int TileSide = 16;

    /// <summary>The number of samples in RGB and YCbCr frames.</summary>
    private const int ColorSamples = 3;

    /// <summary>The number of generated malformed or valid table mutations.</summary>
    private const int FuzzCases = 64;

    /// <summary>Checks that a gray component is converted with the TIFF photometric polarity.</summary>
    /// <param name="whiteFirst">Whether zero means white.</param>
    /// <param name="expected">The expected packed pixel in RGBA byte order.</param>
    /// <param name="cancellationToken">Cancels segment decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 0x404040FFU)]
    [Arguments(true, 0xBFBFBFFFU)]
    public async Task DecodeGrayHonorsPhotometricPolarity(bool whiteFirst, uint expected, CancellationToken cancellationToken)
    {
        var size = new ImageSize(BlockSide, BlockSide);
        var component = TiffJpegFixtures.Jpeg(size, 1, hasTables: true, neutral: false, redGreenBlueIdentifiers: false);
        var photo = whiteFirst ? TiffPhotometric.WhiteIsZero : TiffPhotometric.BlackIsZero;
        var source = TiffJpegFixtures.Wrap(size, BlockSide, photo, false, [component], []);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(TiffImages.Decode(source, 0, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(IsSolid(pixels, expected)).IsTrue();
        Array.Clear(pixels);
        await using var stream = new MemoryStream(source, writable: false);
        await Assert.That(await TiffStreams.DecodeAsync(stream, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(IsSolid(pixels, expected)).IsTrue();
    }

    /// <summary>Checks the TIFF-declared RGB interpretation, shared tables, and right and bottom clipping.</summary>
    /// <param name="cancellationToken">Cancels segment decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAbbreviatedRedGreenBlueTilesCropsEdgesAndIgnoresGlobalRestartInterval(CancellationToken cancellationToken)
    {
        const int Width = 21;
        const int Height = 19;
        const uint Expected = 0x4080C0FF;
        var size = new ImageSize(Width, Height);
        var tile = TiffJpegFixtures.Jpeg(new(TileSide, TileSide), ColorSamples, hasTables: false, neutral: false, redGreenBlueIdentifiers: false);
        var source = TiffJpegFixtures.Wrap(size, TileSide, TiffPhotometric.RedGreenBlue, true, [tile, tile, tile, tile], TiffJpegFixtures.SharedTables());
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(TiffImages.Decode(source, 0, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(IsSolid(pixels, Expected)).IsTrue();
        Array.Clear(pixels);
        await using var stream = new MemoryStream(source, writable: false);
        await Assert.That(await TiffStreams.DecodeAsync(stream, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(IsSolid(pixels, Expected)).IsTrue();
    }

    /// <summary>Checks two independently coded YCbCr strips whose JPEG component names resemble RGB.</summary>
    /// <param name="cancellationToken">Cancels segment decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAbbreviatedLumaChromaStripsUsesTiffColorAndKeepsRowOrder(CancellationToken cancellationToken)
    {
        const uint FirstColor = 0x9A1240FF;
        const uint SecondColor = 0x808080FF;
        var strip = new ImageSize(BlockSide, BlockSide);
        var size = new ImageSize(BlockSide, BlockSide + BlockSide);
        var first = TiffJpegFixtures.Jpeg(strip, ColorSamples, hasTables: false, neutral: false, redGreenBlueIdentifiers: true);
        var second = TiffJpegFixtures.Jpeg(strip, ColorSamples, hasTables: false, neutral: true, redGreenBlueIdentifiers: true);
        var encoded = TiffJpegFixtures.Wrap(size, BlockSide, TiffPhotometric.LumaChroma, false, [first, second], TiffJpegFixtures.SharedTables());
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(encoded, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(IsSolid(pixels.AsSpan(0, strip.RedGreenBlueAlphaByteCount), FirstColor)).IsTrue();
        await Assert.That(IsSolid(pixels.AsSpan(strip.RedGreenBlueAlphaByteCount), SecondColor)).IsTrue();
    }

    /// <summary>Checks that a frame cannot omit absent tables or redefine its global tables.</summary>
    /// <param name="duplicates">Whether to provide the same table identifiers in both streams.</param>
    /// <param name="cancellationToken">Cancels segment decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeRejectsMissingOrRedefinedTables(bool duplicates, CancellationToken cancellationToken)
    {
        var size = new ImageSize(BlockSide, BlockSide);
        var jpeg = TiffJpegFixtures.Jpeg(size, 1, hasTables: duplicates, neutral: false, redGreenBlueIdentifiers: false);
        var tables = duplicates ? TiffJpegFixtures.SharedTables() : [];
        var source = TiffJpegFixtures.Wrap(size, BlockSide, TiffPhotometric.BlackIsZero, false, [jpeg], tables);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => TiffImages.Decode(source, 0, output, cancellationToken)).Throws<InvalidDataException>();
        await using var stream = new MemoryStream(source, writable: false);
        await Assert.That(async () => await TiffStreams.DecodeAsync(stream, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Mutates or truncates the shared tables without changing the image dimensions.</summary>
    /// <param name="cancellationToken">Cancels property testing and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeMutatedTablesRejectsOrKeepsWritesInsideDeclaredImage(CancellationToken cancellationToken)
    {
        var size = new ImageSize(BlockSide, BlockSide);
        var jpeg = TiffJpegFixtures.Jpeg(size, 1, hasTables: false, neutral: false, redGreenBlueIdentifiers: false);
        var tables = TiffJpegFixtures.SharedTables();
        var generator = Gen.Select(
            Gen.Int[0, tables.Length - 1],
            Gen.Byte[1, byte.MaxValue],
            Gen.Int[1, tables.Length],
            static (index, mask, length) => new TableMutation(index, mask, length));
        await Assert.That(() => generator.Sample(
            mutation => KeepsOutputBounded(size, jpeg, tables, mutation, cancellationToken),
            iter: FuzzCases,
            threads: 1)).ThrowsNothing();
    }

    /// <summary>Checks a uniform region against an independently specified RGBA pixel.</summary>
    /// <param name="pixels">The unpacked RGBA8 bytes.</param>
    /// <param name="expected">The expected pixel in big-endian byte order.</param>
    /// <returns>Whether every pixel equals the reference.</returns>
    private static bool IsSolid(ReadOnlySpan<byte> pixels, uint expected)
    {
        while (!pixels.IsEmpty)
        {
            if (BinaryPrimitives.ReadUInt32BigEndian(pixels) != expected)
            {
                return false;
            }

            pixels = pixels[ImageSize.PixelBytes..];
        }

        return true;
    }

    /// <summary>Checks that damaged table data does not modify the bytes around the requested output.</summary>
    /// <param name="size">The unchanged sample image dimensions.</param>
    /// <param name="jpeg">The abbreviated frame.</param>
    /// <param name="tables">The unchanged shared tables.</param>
    /// <param name="mutation">The generated mutation and retained byte length.</param>
    /// <param name="cancellationToken">Cancels JPEG decoding.</param>
    /// <returns>Whether the guard bytes remain untouched after decoding or rejection.</returns>
    private static bool KeepsOutputBounded(ImageSize size, byte[] jpeg, byte[] tables, TableMutation mutation, CancellationToken cancellationToken)
    {
        const int GuardBytes = 8;
        const byte Guard = 0xA5;
        var mutated = tables.ToArray();
        mutated[mutation.Index] ^= mutation.Mask;
        var encoded = TiffJpegFixtures.Wrap(size, BlockSide, TiffPhotometric.BlackIsZero, false, [jpeg], mutated[..mutation.Length]);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount + GuardBytes + GuardBytes];
        pixels.AsSpan().Fill(Guard);
        try
        {
            if (TiffImages.Decode(encoded, 0, pixels.AsSpan(GuardBytes, size.RedGreenBlueAlphaByteCount), cancellationToken) != size)
            {
                return false;
            }
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            // Corrupted table data can be rejected without changing the surrounding bytes.
        }

        return pixels.AsSpan(0, GuardBytes).IndexOfAnyExcept(Guard) < 0
            && pixels.AsSpan(pixels.Length - GuardBytes).IndexOfAnyExcept(Guard) < 0;
    }

    /// <summary>A byte mutation and optional ending truncation of a global JPEG table stream.</summary>
    /// <param name="Index">The byte to alter.</param>
    /// <param name="Mask">The bits to flip.</param>
    /// <param name="Length">The number of bytes retained in the TIFF tag.</param>
    private readonly record struct TableMutation(int Index, byte Mask, int Length);
}
