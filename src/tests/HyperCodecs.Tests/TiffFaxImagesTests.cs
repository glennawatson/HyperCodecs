// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the fax profiles and directory validation at the public entry points.</summary>
public sealed class TiffFaxImagesTests
{
    /// <summary>The common page width of the independently encoded fixtures.</summary>
    private const int Width = 1728;

    /// <summary>The common page height of the independently encoded fixtures.</summary>
    private const int Height = 41;

    /// <summary>A little-endian single-page Profile S fixture encoded by libtiff via ImageMagick.</summary>
    private const string ProfileS = "image-tiff-fx-s.tif";

    /// <summary>A big-endian Profile F fixture with doubly modified read and MH pages encoded by libtiff via ImageMagick.</summary>
    private const string ProfileF = "image-tiff-fx-f.tif";

    /// <summary>The header offset storing the first directory address.</summary>
    private const int FirstDirectoryPosition = 4;

    /// <summary>The encoded length of a TIFF directory entry.</summary>
    private const int EntryLength = 12;

    /// <summary>The position of the inline value or indirect offset within an entry.</summary>
    private const int ValuePosition = 8;

    /// <summary>The tag pointing to the file's optional global parameter directory.</summary>
    private const ushort GlobalParametersTag = 400;

    /// <summary>The tag naming the fax profile.</summary>
    private const ushort FaxProfileTag = 402;

    /// <summary>The tag recording the fax resolution denominator and numerator.</summary>
    private const ushort HorizontalResolutionTag = 282;

    /// <summary>The unsupported profile number for JBIG fax.</summary>
    private const byte JbigProfile = 3;

    /// <summary>The minimal monochrome profile number.</summary>
    private const byte MinimalProfile = 1;

    /// <summary>The page count for the two-page fixture.</summary>
    private const int TwoPages = 2;

    /// <summary>The time limit for the bounded directory mutations, in milliseconds.</summary>
    private const int FuzzTimeout = 10_000;

    /// <summary>Verifies returned dimensions and all pixels against libtiff red-green-blue-alpha output.</summary>
    /// <param name="name">The encoded fixture file.</param>
    /// <param name="page">The index to decode.</param>
    /// <param name="pageCount">The expected number of directories.</param>
    /// <param name="checksumSuffix">The suffix of the decoded-pixel checksum file.</param>
    /// <param name="cancellationToken">Cancels I/O and decoding.</param>
    /// <returns>A task that completes after checking the pixels.</returns>
    [Test]
    [Arguments(ProfileS, 0, 1, ".sha256")]
    [Arguments(ProfileF, 0, TwoPages, ".sha256")]
    [Arguments(ProfileF, 1, TwoPages, ".page-1.sha256")]
    public async Task Decode_FaxPage_MatchesReference(string name, int page, int pageCount, string checksumSuffix, CancellationToken cancellationToken)
    {
        var path = Fixture(name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var expected = await File.ReadAllTextAsync(path + checksumSuffix, cancellationToken).ConfigureAwait(false);
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(TiffFaxImages.GetPageCount(source, cancellationToken)).IsEqualTo(pageCount);
        await Assert.That(TiffFaxImages.GetSize(source, page, cancellationToken)).IsEqualTo(size);
        await Assert.That(TiffFaxImages.Decode(source, page, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexStringLower(SHA256.HashData(pixels))).IsEqualTo(expected.Trim());
        var packed = new byte[size.BilevelByteCount];
        await Assert.That(TiffImages.DecodeBilevel(source, page, packed, cancellationToken)).IsEqualTo(size);
        await Assert.That(PackedMatches(packed, pixels, size)).IsTrue();
    }

    /// <summary>Rejects a valid TIFF image when its fax metadata declares an unsupported profile.</summary>
    /// <param name="cancellationToken">Cancels fixture loading.</param>
    /// <returns>A task that completes after checking the rejection.</returns>
    [Test]
    public async Task GetSize_DeclaredJbigProfile_RejectsPage(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(ProfileF), cancellationToken).ConfigureAwait(false);
        SetGlobalProfile(source, JbigProfile);
        await Assert.That(() => TiffFaxImages.GetSize(source, 0, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a request for the first page past the end of the directory chain.</summary>
    /// <param name="cancellationToken">Cancels fixture loading.</param>
    /// <returns>A task that completes after checking the rejection.</returns>
    [Test]
    public async Task GetSize_IndexEqualsPageCount_RejectsIndex(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(ProfileF), cancellationToken).ConfigureAwait(false);
        await Assert.That(() => TiffFaxImages.GetSize(source, TwoPages, cancellationToken))
            .Throws<ArgumentOutOfRangeException>().WithMessageContaining("pageIndex");
    }

    /// <summary>Rejects a Group 4 page presented as a Profile S page.</summary>
    /// <param name="cancellationToken">Cancels fixture loading.</param>
    /// <returns>A task that completes after checking the rejection.</returns>
    [Test]
    public async Task GetSize_ModifiedModifiedReadPageDeclaresProfileS_RejectsPage(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(ProfileF), cancellationToken).ConfigureAwait(false);
        SetGlobalProfile(source, MinimalProfile);
        await Assert.That(() => TiffFaxImages.GetSize(source, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a big-endian resolution with no denominator.</summary>
    /// <param name="cancellationToken">Cancels fixture loading.</param>
    /// <returns>A task that completes after checking the rejection.</returns>
    [Test]
    public async Task GetSize_ZeroResolutionDenominator_RejectsPage(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(ProfileF), cancellationToken).ConfigureAwait(false);
        var directory = FirstBigEndianDirectory(source);
        var entry = FindBigEndianEntry(source, directory, HorizontalResolutionTag);
        var numerator = BinaryPrimitives.ReadInt32BigEndian(source.AsSpan(entry + ValuePosition));
        source.AsSpan(numerator + sizeof(uint), sizeof(uint)).Clear();
        await Assert.That(() => TiffFaxImages.GetSize(source, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a self-referencing page rather than counting it indefinitely.</summary>
    /// <param name="cancellationToken">Cancels loading and traversal.</param>
    /// <returns>A task that completes after checking cycle detection.</returns>
    [Test]
    public async Task GetPageCount_CyclicDirectoryChain_RejectsFile(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(ProfileF), cancellationToken).ConfigureAwait(false);
        var first = FirstBigEndianDirectory(source);
        var count = BinaryPrimitives.ReadUInt16BigEndian(source.AsSpan(first));
        var next = source.AsSpan(first + sizeof(ushort) + (EntryLength * count));
        BinaryPrimitives.WriteInt32BigEndian(next, first);
        await Assert.That(() => TiffFaxImages.GetPageCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks seeded valid, damaged, and truncated directory inputs with a bounded trial count.</summary>
    /// <param name="cancellationToken">Cancels loading and validation.</param>
    /// <returns>A task that completes after checking all trials.</returns>
    [Test]
    [Timeout(FuzzTimeout)]
    public async Task GetPageCount_SeededDirectoryMutations_ReturnsCountOrRejectsData(CancellationToken cancellationToken)
    {
        const int trialCount = 256;
        const int seed = 3949;
        const int truncateInterval = 4;
        const int maskLimit = byte.MaxValue + 1;
        var source = await File.ReadAllBytesAsync(Fixture(ProfileF), cancellationToken).ConfigureAwait(false);
        var random = new SeededRandom(seed);
        var rejected = 0;
        for (var trial = 0; trial < trialCount; trial++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mutated = (byte[])source.Clone();
            mutated[random.Next(mutated.Length)] ^= (byte)random.Next(1, maskLimit);
            var length = trial % truncateInterval == 0 ? random.Next(mutated.Length) : mutated.Length;
            rejected += await CheckDirectoryMutation(mutated.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
        }

        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Checks that a cancelled operation does not traverse the first directory.</summary>
    /// <param name="cancellationToken">Cancels fixture loading.</param>
    /// <returns>A task that completes after the cancellation check.</returns>
    [Test]
    public async Task GetPageCount_Cancelled_ThrowsCancellation(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(ProfileS), cancellationToken).ConfigureAwait(false);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync().ConfigureAwait(false);
        await Assert.That(() => TiffFaxImages.GetPageCount(source, cancelled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks the page count from a mutation that is not rejected as malformed.</summary>
    /// <param name="source">The changed fixture.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>One for a rejected input, otherwise zero.</returns>
    private static async Task<int> CheckDirectoryMutation(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        int count;
        try
        {
            count = TiffFaxImages.GetPageCount(source.Span, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return 1;
        }
        catch (NotSupportedException)
        {
            return 1;
        }

        await Assert.That(count).IsBetween(1, TwoPages);
        return 0;
    }

    /// <summary>Replaces the profile in the global directory of the controlled big-endian fixture.</summary>
    /// <param name="source">The Profile F fixture bytes to mutate.</param>
    /// <param name="profile">The replacement profile number.</param>
    private static void SetGlobalProfile(Span<byte> source, byte profile)
    {
        var first = FirstBigEndianDirectory(source);
        var pointer = FindBigEndianEntry(source, first, GlobalParametersTag);
        var global = BinaryPrimitives.ReadInt32BigEndian(source[(pointer + ValuePosition)..]);
        var entry = FindBigEndianEntry(source, global, FaxProfileTag);
        source[entry + ValuePosition] = profile;
    }

    /// <summary>Finds the first directory in the known big-endian fixture.</summary>
    /// <param name="source">The Profile F fixture bytes.</param>
    /// <returns>The byte offset of the first page directory.</returns>
    private static int FirstBigEndianDirectory(ReadOnlySpan<byte> source) =>
        BinaryPrimitives.ReadInt32BigEndian(source[FirstDirectoryPosition..]);

    /// <summary>Locates a tag before mutating the known big-endian fixture.</summary>
    /// <param name="source">The Profile F fixture bytes.</param>
    /// <param name="directory">The byte offset of the directory to search.</param>
    /// <param name="tag">The tag to locate.</param>
    /// <returns>The byte offset of the tag's entry.</returns>
    /// <exception cref="InvalidDataException">The expected tag is missing.</exception>
    private static int FindBigEndianEntry(ReadOnlySpan<byte> source, int directory, ushort tag)
    {
        var entries = BinaryPrimitives.ReadUInt16BigEndian(source[directory..]);
        for (var index = 0; index < entries; index++)
        {
            var entry = directory + sizeof(ushort) + (index * EntryLength);
            if (BinaryPrimitives.ReadUInt16BigEndian(source[entry..]) == tag)
            {
                return entry;
            }
        }

        throw new InvalidDataException($"Fixture is missing the expected TIFF tag {tag}.");
    }

    /// <summary>Checks packed bilevel output against the externally verified red-green-blue-alpha raster.</summary>
    /// <param name="packed">The one-is-white rows.</param>
    /// <param name="redGreenBlueAlpha">The independently verified red-green-blue-alpha samples.</param>
    /// <param name="size">The dimensions shared by both layouts.</param>
    /// <returns>Whether the visible samples agree.</returns>
    private static bool PackedMatches(ReadOnlySpan<byte> packed, ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size)
    {
        const int Bits = 8;
        var stride = ImageSize.BilevelRowBytes(size.Width);
        for (var y = 0; y < size.Height; y++)
        {
            var row = packed.Slice(y * stride, stride);
            var pixels = redGreenBlueAlpha[(y * size.Width * ImageSize.PixelBytes)..];
            for (var x = 0; x < size.Width; x++)
            {
                var white = (row[x / Bits] & (1 << (Bits - 1 - (x % Bits)))) != 0;
                if (white != (pixels[x * ImageSize.PixelBytes] == byte.MaxValue))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Locates a test fixture relative to the current test executable.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The full path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
