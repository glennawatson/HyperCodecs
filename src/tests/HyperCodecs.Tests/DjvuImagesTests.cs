// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;
using static HyperCodecs.Tests.DjvuTestFiles;

namespace HyperCodecs.Tests;

/// <summary>Verifies DjVu container traversal, framing, and managed raster output.</summary>
public class DjvuImagesTests
{
    /// <summary>The independent Group 4 fixture and its expected RGBA digest.</summary>
    private const string Group4Fixture = "image-group4.djvu";

    /// <summary>The number of samples in one MMR test row.</summary>
    private const ushort MaskWidth = 8;

    /// <summary>The number of one-row stripes in the MMR test.</summary>
    private const ushort MaskRows = 2;

    /// <summary>The AT&amp;T signature and FORM header.</summary>
    private const int OuterHeaderLength = sizeof(uint) + sizeof(uint) + sizeof(uint);

    /// <summary>The byte marking the first position past a decoded page in the mutation test.</summary>
    private const byte Canary = 0x5A;

    /// <summary>Gets the colour value for an opaque black RGBA pixel.</summary>
    private static ReadOnlySpan<byte> Black => [0, 0, 0, 0xFF];

    /// <summary>Gets the colour value for an opaque white RGBA pixel.</summary>
    private static ReadOnlySpan<byte> White => [0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>Checks the decoded page against the original Group 4 fixture's expected RGBA bytes.</summary>
    /// <param name="cancellationToken">Cancels fixture I/O and decompression.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Group4Fixture_MatchesIndependentDigest(CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", Group4Fixture);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = DjvuImages.GetSize(source, 0, cancellationToken);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = DjvuImages.Decode(source, 0, destination, cancellationToken);

        await Assert.That(actual).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(destination))).IsEqualTo(expected.Trim());
    }

    /// <summary>Verifies that stripe reference lines restart and reverse video flips the selected pixels.</summary>
    /// <param name="flags">The MMR striped and optional inversion bits.</param>
    /// <param name="topBlack">Whether the top stripe displays as black.</param>
    /// <param name="cancellationToken">Cancels discovery and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0x02, true)]
    [Arguments((byte)0x03, false)]
    public async Task Decode_StripedMask_ProducesExpectedRows(byte flags, bool topBlack, CancellationToken cancellationToken)
    {
        var source = Wrap(CreateStripedPage(flags));
        var size = new ImageSize(MaskWidth, MaskRows);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        var expected = new byte[destination.Length];
        FillRow(expected, 0, topBlack);
        FillRow(expected, 1, !topBlack);

        _ = DjvuImages.Decode(source, 0, destination, cancellationToken);

        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies that non-page components do not count and that the directory controls page order.</summary>
    /// <param name="cancellationToken">Cancels discovery.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_BundledDocument_UsesDirectoryOrder(CancellationToken cancellationToken)
    {
        const ushort FirstWidth = 3;
        const ushort LastWidth = 7;
        const int PageCount = 2;
        const ushort Components = PageCount + 1;
        const int DirectoryHeaderLength = 1 + sizeof(ushort);
        var first = CreateForm("DJVU"u8, CreateInformation(FirstWidth, 1));
        var shared = CreateForm("DJVI"u8, []);
        var last = CreateForm("DJVU"u8, CreateInformation(LastWidth, 1));
        var directory = new byte[DirectoryHeaderLength + (Components * sizeof(uint))];
        directory[0] = 0x81;
        BinaryPrimitives.WriteUInt16BigEndian(directory.AsSpan(1), Components);

        // The FORM header adds one FourCC after AT&T, then DIRM has its own header and alignment.
        var firstOffset = OuterHeaderLength + sizeof(uint) + sizeof(uint) + sizeof(uint) + directory.Length + 1;
        BinaryPrimitives.WriteInt32BigEndian(directory.AsSpan(DirectoryHeaderLength), firstOffset + first.Length + shared.Length);
        BinaryPrimitives.WriteInt32BigEndian(directory.AsSpan(DirectoryHeaderLength + sizeof(uint)), firstOffset + first.Length);
        BinaryPrimitives.WriteInt32BigEndian(directory.AsSpan(DirectoryHeaderLength + sizeof(uint) + sizeof(uint)), firstOffset);
        var source = Wrap(CreateForm("DJVM"u8, CreateChunk("DIRM"u8, directory), first, shared, last));

        await Assert.That(DjvuImages.GetPageCount(source, cancellationToken)).IsEqualTo(PageCount);
        await Assert.That(DjvuImages.GetSize(source, 0, cancellationToken)).IsEqualTo(new(LastWidth, 1));
        await Assert.That(DjvuImages.GetSize(source, 1, cancellationToken)).IsEqualTo(new(FirstWidth, 1));
        await Assert.That(() => DjvuImages.GetSize(source, PageCount, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that a full-size JPEG background or fully selected foreground preserves the JPEG pixels.</summary>
    /// <param name="foreground">Whether the JPEG supplies the foreground or background colour layer.</param>
    /// <param name="cancellationToken">Cancels fixture I/O and decompression.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_JpegLayer_PreservesJpegPixels(bool foreground, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-baseline.jpg");
        var jpeg = await File.ReadAllBytesAsync(path, cancellationToken);
        var size = ImageDecoders.GetSize(jpeg, cancellationToken);
        var information = CreateInformation((ushort)size.Width, (ushort)size.Height);
        var page = foreground
            ? CreateForm("DJVU"u8, information, CreateChunk("FGjp"u8, jpeg), CreateSolidMask(size))
            : CreateForm("DJVU"u8, information, CreateChunk("BGjp"u8, jpeg));
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        var destination = new byte[size.RedGreenBlueAlphaByteCount];

        _ = ImageDecoders.Decode(jpeg, expected, cancellationToken);
        _ = DjvuImages.Decode(Wrap(page), 0, destination, cancellationToken);

        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects a truncated form before exposing its page.</summary>
    /// <param name="cancellationToken">Cancels page discovery.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_TruncatedForm_RejectsChunkLength(CancellationToken cancellationToken)
    {
        var source = Wrap(CreateStripedPage(0x02));
        await Assert.That(() => DjvuImages.GetSize(source.AsSpan(0, source.Length - 1), 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that dimensions can be inspected even if the image uses an unsupported codec.</summary>
    /// <param name="cancellationToken">Cancels page discovery.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_WaveletPage_RejectsUnsupportedRaster(CancellationToken cancellationToken)
    {
        var source = Wrap(CreateForm("DJVU"u8, CreateInformation(1, 1), CreateChunk("BG44"u8, [0])));
        var output = new byte[ImageSize.PixelBytes];

        await Assert.That(DjvuImages.GetSize(source, 0, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(() => DjvuImages.Decode(source, 0, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects every strict prefix of a document whose outer form includes all its trailing bytes.</summary>
    /// <param name="cancellationToken">Cancels the truncation sweep.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedPrefixes_RejectsEveryIncompleteForm(CancellationToken cancellationToken)
    {
        var source = Wrap(CreateStripedPage(0x02));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];
        for (var length = 0; length < source.Length; length++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var prefix = source.AsMemory(0, length);
            await Assert.That(() => DjvuImages.Decode(prefix, 0, output, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Exercises each byte of a striped document without letting a successful decode overwrite its output bounds.</summary>
    /// <param name="cancellationToken">Cancels the mutation sweep.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ByteMutations_RejectsOrWritesWithinDestination(CancellationToken cancellationToken)
    {
        const int MaximumTestDimension = 64;
        var source = Wrap(CreateStripedPage(0x02));
        var mutated = new byte[source.Length];
        var output = new byte[new ImageSize(MaximumTestDimension, MaximumTestDimension).RedGreenBlueAlphaByteCount + 1];
        var accepted = 0;
        for (var offset = 0; offset < source.Length; offset++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source.CopyTo(mutated, 0);
            mutated[offset] = (byte)~mutated[offset];
            var written = DecodeMutation(mutated, output, MaximumTestDimension, cancellationToken);
            if (written == 0)
            {
                continue;
            }

            await Assert.That(output[written]).IsEqualTo(Canary);
            accepted++;
        }

        await Assert.That(accepted).IsGreaterThan(0);
    }

    /// <summary>Decodes a bounded mutation and accepts only documented input failures.</summary>
    /// <param name="source">The mutated document.</param>
    /// <param name="output">The output with one extra canary byte.</param>
    /// <param name="limit">The maximum dimension allowed in the fuzz loop.</param>
    /// <param name="cancellationToken">Cancels page parsing and decoding.</param>
    /// <returns>The number of bytes written, or zero for rejected input.</returns>
    private static int DecodeMutation(byte[] source, byte[] output, int limit, CancellationToken cancellationToken)
    {
        try
        {
            var size = DjvuImages.GetSize(source, 0, cancellationToken);
            if (size.Width > limit || size.Height > limit)
            {
                return 0;
            }

            output[size.RedGreenBlueAlphaByteCount] = Canary;
            _ = DjvuImages.Decode(source, 0, output, cancellationToken);
            return size.RedGreenBlueAlphaByteCount;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return 0;
        }
    }

    /// <summary>Writes an expected black or white row in the fixture buffer.</summary>
    /// <param name="destination">The expected image.</param>
    /// <param name="row">The top-down row index.</param>
    /// <param name="black">Whether the row is black.</param>
    private static void FillRow(Span<byte> destination, int row, bool black)
    {
        var pixel = black ? Black : White;
        const int stride = MaskWidth * ImageSize.PixelBytes;
        for (var offset = row * stride; offset < (row + 1) * stride; offset += ImageSize.PixelBytes)
        {
            pixel.CopyTo(destination[offset..]);
        }
    }
}
