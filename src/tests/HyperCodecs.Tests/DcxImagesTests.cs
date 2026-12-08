// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks multipage DCX images encoded independently by ImageMagick.</summary>
public sealed class DcxImagesTests
{
    /// <summary>The number of pages in the fixture.</summary>
    private const int PageCount = 2;

    /// <summary>The position of the second page offset.</summary>
    private const int SecondPageWord = sizeof(uint) + sizeof(uint);

    /// <summary>The PCX header size in bytes.</summary>
    private const int PcxHeaderBytes = 128;

    /// <summary>The largest number of pages a DCX directory can hold.</summary>
    private const int MaximumPages = 1024;

    /// <summary>The signature, two offsets and the terminator in the fixture.</summary>
    private const int UsedDirectoryBytes = (1 + PageCount + 1) * sizeof(uint);

    /// <summary>The greatest mask needed to flip one bit of a byte.</summary>
    private const int HighBit = 0x80;

    /// <summary>The interval between truncations in the bounded fuzz test.</summary>
    private const int TruncationStride = 67;

    /// <summary>Gets the fixture with an indexed page followed by a truecolour page.</summary>
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-dcx-pages.dcx");

    /// <summary>Verifies that both PCX layouts match independent RGBA reference hashes.</summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <param name="width">The reference width.</param>
    /// <param name="height">The reference height.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 13, 5)]
    [Arguments(1, 257, 193)]
    public async Task Decode_IndexedAndTrueColourPages_MatchesReference(int pageIndex, int width, int height, CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        var hashes = await File.ReadAllLinesAsync($"{Fixture}.sha256", cancellationToken);
        var size = DcxImages.GetSize(source, pageIndex, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        var decoded = DcxImages.Decode(source, pageIndex, output, cancellationToken);

        await Assert.That(DcxImages.GetPageCount(source, cancellationToken)).IsEqualTo(PageCount);
        await Assert.That(size).IsEqualTo(new(width, height));
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(hashes[pageIndex]);
    }

    /// <summary>Verifies that page offsets work without the optional zero padding after the terminator.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CompactDirectory_MatchesReference(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        var hashes = await File.ReadAllLinesAsync($"{Fixture}.sha256", cancellationToken);
        var compact = CompactDirectory(source, includeTerminator: true);
        var size = DcxImages.GetSize(compact, 0, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        _ = DcxImages.Decode(compact, 0, output, cancellationToken);

        await Assert.That(DcxImages.GetPageCount(compact, cancellationToken)).IsEqualTo(PageCount);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(hashes[0]);
    }

    /// <summary>Verifies that a later page can be decoded without opening a damaged first page.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BrokenFirstPage_DecodesSecondPage(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        var hashes = await File.ReadAllLinesAsync($"{Fixture}.sha256", cancellationToken);
        source[(int)ReadOffset(source, sizeof(uint))] = 0;
        var size = DcxImages.GetSize(source, 1, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];

        _ = DcxImages.Decode(source, 1, output, cancellationToken);

        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(hashes[1]);
    }

    /// <summary>Rejects an embedded PCX page that has only its header before the next page starts.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedPage_DoesNotReadIntoTheNextPage(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        var size = DcxImages.GetSize(source, 0, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var firstPage = ReadOffset(source, sizeof(uint));
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(SecondPageWord), firstPage + PcxHeaderBytes);

        await Assert.That(() => DcxImages.Decode(source, 0, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an offset overlapping a page header or lying beyond the input.</summary>
    /// <param name="delta">An offset relative to the first page start.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(1U)]
    [Arguments((uint)int.MaxValue)]
    public async Task GetPageCount_OutOfBoundsOrOverlappingPage_RejectsDirectory(uint delta, CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        var firstPage = ReadOffset(source, sizeof(uint));
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(SecondPageWord), firstPage + delta);

        await Assert.That(() => DcxImages.GetPageCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a shortened directory whose offsets run up to the first PCX page without a terminator.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_CompactDirectoryWithoutTerminator_RejectsDirectory(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        var compact = CompactDirectory(source, includeTerminator: false);

        await Assert.That(() => DcxImages.GetPageCount(compact, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Allows all offset words to be in use when the directory contains the maximum number of pages.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_FullDirectory_CountsEveryOffset(CancellationToken cancellationToken)
    {
        var fixture = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        const int headerLength = (1 + MaximumPages) * sizeof(uint);
        var source = new byte[headerLength + (MaximumPages * PcxHeaderBytes)];
        fixture.AsSpan(0, sizeof(uint)).CopyTo(source);
        for (var page = 0; page < MaximumPages; page++)
        {
            var position = (1 + page) * sizeof(uint);
            var offset = (uint)(headerLength + (page * PcxHeaderBytes));
            BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(position), offset);
        }

        await Assert.That(DcxImages.GetPageCount(source, cancellationToken)).IsEqualTo(MaximumPages);
    }

    /// <summary>Rejects a file that lacks the DCX signature before inspecting any page offset.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_UnknownSignature_RejectsFile(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        source[0] = 0;

        await Assert.That(() => DcxImages.GetPageCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects the empty page marker when it appears as the first offset.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCount_EmptyDirectory_RejectsFile(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(sizeof(uint)), 0);

        await Assert.That(() => DcxImages.GetPageCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the complete valid range of zero-based page indices.</summary>
    /// <param name="pageIndex">The requested page index.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(PageCount)]
    public async Task GetSize_InvalidIndex_ThrowsArgumentOutOfRange(int pageIndex, CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);

        await Assert.That(() => DcxImages.GetSize(source, pageIndex, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies that cancellation is checked before the directory is read.</summary>
    /// <param name="cancellationToken">Cancels fixture loading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CancelledOperation_ThrowsCancellation(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.That(() => DcxImages.Decode(source, 0, [], cancelled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Flips each bit of the signature, used page offsets and terminator without accepting unexpected exceptions.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DirectoryBitFlips_FailsOnlyWithInvalidData(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        var output = MakeFuzzOutput(source, cancellationToken);
        var rejected = 0;
        for (var position = 0; position < UsedDirectoryBytes; position++)
        {
            var original = source[position];
            for (var mask = 1; mask <= HighBit; mask <<= 1)
            {
                source[position] = (byte)(original ^ mask);
                if (RejectsFuzzInput(source, output, cancellationToken))
                {
                    rejected++;
                }
            }

            source[position] = original;
        }

        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Exercises progressively truncated headers, directories and PCX payloads without unexpected exceptions.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedPrefixes_FailsOnlyWithInvalidData(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture, cancellationToken);
        var output = MakeFuzzOutput(source, cancellationToken);
        var rejected = 0;
        for (var length = 0; length < source.Length; length += TruncationStride)
        {
            if (RejectsFuzzInput(source.AsMemory(0, length), output, cancellationToken))
            {
                rejected++;
            }
        }

        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Reads a fixture directory word.</summary>
    /// <param name="source">The fixture.</param>
    /// <param name="position">The byte position of the word.</param>
    /// <returns>The embedded PCX offset.</returns>
    private static uint ReadOffset(ReadOnlySpan<byte> source, int position) => BinaryPrimitives.ReadUInt32LittleEndian(source[position..]);

    /// <summary>Allocates a fixed output budget based on the fixture's larger page.</summary>
    /// <param name="source">The unmodified fixture.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The shared fuzz output buffer.</returns>
    private static byte[] MakeFuzzOutput(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        new byte[DcxImages.GetSize(source, PageCount - 1, cancellationToken).RedGreenBlueAlphaByteCount];

    /// <summary>Attempts to decode a mutation without allowing it to choose the output allocation.</summary>
    /// <param name="input">The altered or truncated fixture.</param>
    /// <param name="output">The fixed fuzz output buffer.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    /// <returns>Whether a format error rejected the input.</returns>
    private static bool RejectsFuzzInput(ReadOnlyMemory<byte> input, Span<byte> output, CancellationToken cancellationToken)
    {
        try
        {
            var lastPage = DcxImages.GetPageCount(input.Span, cancellationToken) - 1;
            var size = DcxImages.GetSize(input.Span, lastPage, cancellationToken);
            if (size.RedGreenBlueAlphaByteCount <= output.Length)
            {
                _ = DcxImages.Decode(input, lastPage, output, cancellationToken);
            }

            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>Removes directory padding and rebases both page offsets.</summary>
    /// <param name="source">The fixture with a padded directory.</param>
    /// <param name="includeTerminator">Whether to leave a zero sentinel after the offsets.</param>
    /// <returns>A copy with the shortened directory.</returns>
    private static byte[] CompactDirectory(ReadOnlySpan<byte> source, bool includeTerminator)
    {
        var firstPage = (int)ReadOffset(source, sizeof(uint));
        var secondPage = ReadOffset(source, SecondPageWord);
        var compactLength = (1 + PageCount + (includeTerminator ? 1 : 0)) * sizeof(uint);
        var removed = firstPage - compactLength;
        var compact = new byte[source.Length - removed];
        source[..sizeof(uint)].CopyTo(compact);
        BinaryPrimitives.WriteUInt32LittleEndian(compact.AsSpan(sizeof(uint)), (uint)compactLength);
        BinaryPrimitives.WriteUInt32LittleEndian(compact.AsSpan(SecondPageWord), secondPage - (uint)removed);
        source[firstPage..].CopyTo(compact.AsSpan(compactLength));
        return compact;
    }
}
