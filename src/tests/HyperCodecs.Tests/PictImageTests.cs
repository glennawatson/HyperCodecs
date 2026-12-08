// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Pict;
using HyperCodecs.Tests.Pict;

namespace HyperCodecs.Tests;

/// <summary>Checks QuickDraw playback against reference pixel patterns.</summary>
public class PictImageTests
{
    /// <summary>The standalone file prefix before the resource.</summary>
    private const int FileHeaderSize = 512;

    /// <summary>The width of the rectangle sample.</summary>
    private const int VectorWidth = 4;

    /// <summary>The sample height shared by the raster and vector fixtures.</summary>
    private const int FixtureHeight = 2;

    /// <summary>The width of the monochrome sample.</summary>
    private const int BitmapWidth = 8;

    /// <summary>PICT 1 with a red paintRect between columns 1 and 3.</summary>
    private const string VectorPicture = "0000000000000002000411010E000000CD310000000100020003FF";

    /// <summary>The repeated row with red between white pixels.</summary>
    private const string ExpectedVectorRow = "FFFFFFFFFF0000FFFF0000FFFFFFFFFF";

    /// <summary>PICT 1 with an 8x2 bitmap stored as uncompressed, word-aligned rows.</summary>
    private const string BitmapPicture = "0000000000000002000811019000020000000000020008000000000002000800000000000200080000AA005500FF";

    /// <summary>The alternating black and white samples in two rows.</summary>
    private const string ExpectedBitmap =
        "000000FFFFFFFFFF000000FFFFFFFFFF000000FFFFFFFFFF000000FFFFFFFFFF"
        + "FFFFFFFF000000FFFFFFFFFF000000FFFFFFFFFF000000FFFFFFFFFF000000FF";

    /// <summary>Extended PICT 2 with an odd-length comment, a reserved opcode, and two planar RGB PackBits rows.</summary>
    private const string DirectPicture =
        "00000000000000020002001102FF0C00FFFE00000048000000480000000000000002000200000000"
        + "00A100000001AA000101BBBB"
        + "009A000000FF80080000000000020002000000040000000000480000004800000010002000030008000000000000000000000000"
        + "000000000002000200000000000200020040"
        + "0705FF0000FF0000070500FF00FFFFFF00FF";

    /// <summary>Two rows containing red, green, blue and white, respectively.</summary>
    private const string ExpectedDirect = "FF0000FF00FF00FF0000FFFFFFFFFFFF";

    /// <summary>The width of the component row that exercises a vector and its scalar tail.</summary>
    private const int AlphaWidth = 17;

    /// <summary>One packed ARGB scan line with a red ramp and three constant channels.</summary>
    private const string AlphaPicture =
        "00000000000000010011001102FF0C00FFFE00000048000000480000000000000001001100000000"
        + "009A000000FF80440000000000010011000000040000000000480000004800000010002000040008000000000000000000000000"
        + "000000000001001100000000000100110000"
        + "18F04410000102030405060708090A0B0C0D0E0F10F022F0330000FF";

    /// <summary>A four-color indexed row scaled into and clipped by a larger frame.</summary>
    private const string ScaledIndexedPicture =
        "00000000000000020006001102FF0C00FFFE00000048000000480000000000000002000600000000"
        + "0001000A0000000000020005"
        + "009880080000000000010004000000000000000000480000004800000000000200010002000000000000000000000000"
        + "0000000000000003000200000000FFFF0000FFFF000000000003FFFFFFFFFFFF00010000FFFF0000"
        + "000000000001000400000000000200080000"
        + "04001BFA000000FF";

    /// <summary>One output row with duplicated palette samples and a clipped white column.</summary>
    private const string ExpectedScaledRow = "FF0000FFFF0000FF00FF00FF00FF00FF0000FFFFFFFFFFFF";

    /// <summary>Checks exclusive shape bounds and the original QuickDraw color constants.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PictOnePaintRectangle_PreservesWhiteOutside(
        CancellationToken cancellationToken)
    {
        var picture = Convert.FromHexString(VectorPicture);
        var size = PictImage.GetSize(picture, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(size).IsEqualTo(new(VectorWidth, FixtureHeight));
        await Assert.That(PictImage.Decode(picture, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo(ExpectedVectorRow + ExpectedVectorRow);
    }

    /// <summary>Checks that bitmap bit order and row padding are independent of the output stride.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PictOneBitmap_UsesMostSignificantBitFirst(CancellationToken cancellationToken)
    {
        var picture = Convert.FromHexString(BitmapPicture);
        var size = new ImageSize(BitmapWidth, FixtureHeight);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(PictImage.Decode(picture, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo(ExpectedBitmap);
    }

    /// <summary>Checks PICT 2 word alignment and direct pixel plane order in a standalone file.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PictTwoPlanarPixMapAfterOddComment_ExpandsRedGreenBlue(CancellationToken cancellationToken)
    {
        var resource = Convert.FromHexString(DirectPicture);
        var file = new byte[FileHeaderSize + resource.Length];
        resource.CopyTo(file.AsSpan(FileHeaderSize));
        var size = PictImage.GetSize(file, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(PictImage.Matches(file)).IsTrue();
        await Assert.That(PictImage.Decode(file, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo(ExpectedDirect);
    }

    /// <summary>Checks alpha and sample order across a vector block and its scalar tail.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AlphaRedGreenBluePlanarPackBits_PreservesAlphaAndSampleOrder(CancellationToken cancellationToken)
    {
        const uint expectedWithoutRed = 0x44332200;
        var picture = Convert.FromHexString(AlphaPicture);
        var size = new ImageSize(AlphaWidth, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(PictImage.Decode(picture, pixels, cancellationToken)).IsEqualTo(size);
        for (var x = 0; x < AlphaWidth; x++)
        {
            var pixel = BinaryPrimitives.ReadUInt32LittleEndian(pixels.AsSpan(x * ImageSize.PixelBytes));
            await Assert.That(pixel).IsEqualTo(expectedWithoutRed | (uint)x);
        }
    }

    /// <summary>Checks color-table indices, nearest-neighbour scaling and rectangular clipping together.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_IndexedPackBitsWithClip_DrawsOnlyTheVisibleScaledPixels(CancellationToken cancellationToken)
    {
        var picture = Convert.FromHexString(ScaledIndexedPicture);
        var size = PictImage.GetSize(picture, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(PictImage.Decode(picture, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo(ExpectedScaledRow + ExpectedScaledRow);
    }

    /// <summary>Checks that truncation is rejected at each byte in a complete raster picture.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedRaster_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var resource = Convert.FromHexString(DirectPicture);
        var pixels = new byte[new ImageSize(FixtureHeight, FixtureHeight).RedGreenBlueAlphaByteCount];
        for (var length = 0; length < resource.Length; length++)
        {
            var input = resource.AsMemory(0, length);
            await Assert.That(() => PictImage.Decode(input, pixels, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks a PackBits run cannot extend past the current scan line.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OversizePackBitsRun_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int runLengthOffsetFromEnd = 9;
        var picture = Convert.FromHexString(DirectPicture);
        picture[^runLengthOffsetFromEnd] = 0xF9;
        var pixels = new byte[new ImageSize(FixtureHeight, FixtureHeight).RedGreenBlueAlphaByteCount];
        await Assert.That(() => PictImage.Decode(picture, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Mutates version 2 records while holding the dimensions and output capacity fixed.</summary>
    /// <param name="cancellationToken">Cancels the mutation sweep.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DeterministicRecordMutations_StayWithinOutputFrame(CancellationToken cancellationToken)
    {
        const int firstOperationCodeOffset = 40;
        const int guardLength = 16;
        const byte guard = 0xA5;
        var picture = Convert.FromHexString(DirectPicture);
        var size = new ImageSize(FixtureHeight, FixtureHeight);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount + guardLength];
        Array.Fill(pixels, guard);
        for (var offset = firstOperationCodeOffset; offset < picture.Length; offset++)
        {
            var original = picture[offset];
            picture[offset] ^= byte.MaxValue;
            try
            {
                await Assert.That(PictImage.Decode(picture, pixels, cancellationToken)).IsEqualTo(size);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException)
            {
                // Invalid records and valid operations outside the decoder's supported subset are rejected.
            }

            picture[offset] = original;
            await Assert.That(pixels.AsSpan(size.RedGreenBlueAlphaByteCount).IndexOfAnyExcept(guard)).IsEqualTo(-1);
        }
    }

    /// <summary>Checks that bytes without a version marker at either header position are not a picture.</summary>
    /// <param name="length">The number of zero bytes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(5)]
    [Arguments(FileHeaderSize + 88)]
    public async Task Matches_ZeroBytes_ReturnsFalse(int length) =>
        await Assert.That(PictImage.Matches(new byte[length])).IsFalse();

    /// <summary>Checks that a bare resource with a version marker is recognized.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Matches_BareResource_ReturnsTrue() =>
        await Assert.That(PictImage.Matches(PictTestFile.PictureOne(PictTestFile.Square(1)))).IsTrue();

    /// <summary>Checks that a missing version marker is reported as damaged data.</summary>
    /// <param name="length">The number of zero bytes.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(5)]
    [Arguments(FileHeaderSize + 88)]
    public async Task GetSize_ZeroBytes_ThrowsInvalidData(int length, CancellationToken cancellationToken)
    {
        var source = new byte[length];

        await Assert.That(() => PictImage.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a version 1 resource after the 512-byte preamble is found and drawn.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_VersionOneAfterPreamble_DrawsThePicture(CancellationToken cancellationToken)
    {
        byte[] file = [.. new byte[FileHeaderSize], .. PictTestFile.PictureOne(PictTestFile.Square(1), PictTestFile.OperationOne(PictTestFile.PaintRectangle, PictTestFile.Words(0, 0, 1, 1)))];
        var pixels = new byte[ImageSize.PixelBytes];

        await Assert.That(PictImage.Matches(file)).IsTrue();
        await Assert.That(PictImage.Decode(file, pixels, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(pixels)).IsEqualTo(PictTestFile.BlackPixel);
    }

    /// <summary>Checks that a version 2 picture without the header operation code is rejected.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_VersionTwoWithoutHeaderOperation_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int headerOperationOffset = 15;
        var picture = PictTestFile.Picture(PictTestFile.Square(1));
        picture[headerOperationOffset] = 1;

        await Assert.That(() => PictImage.GetSize(picture, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an output that overlaps the picture bytes is refused.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OutputOverlappingTheInput_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var buffer = PictTestFile.Picture(PictTestFile.Square(FixtureHeight));
        var length = new ImageSize(FixtureHeight, FixtureHeight).RedGreenBlueAlphaByteCount;

        await Assert.That(() => DecodeIntoItself(buffer, length, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Decodes a picture into the start of its own bytes.</summary>
    /// <param name="buffer">The picture, which also receives the pixels.</param>
    /// <param name="length">The number of output bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeIntoItself(byte[] buffer, int length, CancellationToken cancellationToken) =>
        PictImage.Decode(buffer.AsMemory(), buffer.AsSpan(0, length), cancellationToken);
}
