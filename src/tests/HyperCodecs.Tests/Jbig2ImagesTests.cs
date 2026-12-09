// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks JBIG2 bounds, file organization and output using independently encoded synthetic images.</summary>
public sealed class Jbig2ImagesTests
{
    /// <summary>The arithmetic encoding of the synthetic shapes.</summary>
    private const string ArithmeticFixture = "jbig2-synthetic-arithmetic.hex";

    /// <summary>The doubly modified read encoding of the same region.</summary>
    private const string ModifiedModifiedReadFixture = "jbig2-synthetic-mmr.hex";

    /// <summary>The arithmetic dictionary and text encoding of the synthetic shapes.</summary>
    private const string TextFixture = "jbig2-synthetic-text.hex";

    /// <summary>The length of the file header including the declared page count.</summary>
    private const int FileHeader = 13;

    /// <summary>The size of an ordinary segment header with no references.</summary>
    private const int SegmentHeader = 11;

    /// <summary>The size of the first segment payload.</summary>
    private const int PageDataLength = 19;

    /// <summary>The offset of the fixture's generic region header.</summary>
    private const int RegionHeaderOffset = FileHeader + SegmentHeader + PageDataLength;

    /// <summary>The offset of the generic region's payload.</summary>
    private const int RegionDataOffset = RegionHeaderOffset + SegmentHeader;

    /// <summary>The length of the arithmetic region payload.</summary>
    private const int ArithmeticDataLength = 85;

    /// <summary>The offset just past the arithmetic region payload.</summary>
    private const int ArithmeticRegionEnd = RegionDataOffset + ArithmeticDataLength;

    /// <summary>The width of the synthetic page.</summary>
    private const int Width = 54;

    /// <summary>The height of the synthetic page.</summary>
    private const int Height = 44;

    /// <summary>Compares the independently decoded pixels with the packed red-green-blue-alpha result.</summary>
    /// <param name="fixture">The hex-encoded standalone JBIG2 file.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ArithmeticFixture)]
    [Arguments(ModifiedModifiedReadFixture)]
    public async Task GenericRegionsMatchReference(string fixture, CancellationToken cancellationToken)
    {
        var source = await ReadFixture(fixture, cancellationToken);
        var expected = await ReadReference(cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Width, Height));
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, destination, cancellationToken)).IsEqualTo(size);
        await Assert.That(Hash(destination)).IsEqualTo(expected);
    }

    /// <summary>Checks that separating the headers from the data does not change the page.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RandomAccessReadsDetachedPayloads(CancellationToken cancellationToken)
    {
        var sequential = await ReadFixture(ArithmeticFixture, cancellationToken);
        var random = ToRandomAccess(sequential);
        var expected = await ReadReference(cancellationToken);
        var size = Jbig2Images.GetSize(random, 1, cancellationToken);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        _ = Jbig2Images.Decode(random, 1, destination, cancellationToken);
        await Assert.That(Hash(destination)).IsEqualTo(expected);
    }

    /// <summary>Checks the page when its embedding format supplies segment bounds instead of file markers.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmbeddedSegmentsDecodeWithoutFileMarkers(CancellationToken cancellationToken)
    {
        var standalone = await ReadFixture(ArithmeticFixture, cancellationToken);
        var expected = await ReadReference(cancellationToken);
        var embedded = standalone.AsMemory(FileHeader, ArithmeticRegionEnd - FileHeader);
        var size = Jbig2Images.GetEmbeddedSize(embedded.Span, 1, cancellationToken);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        _ = Jbig2Images.DecodeEmbedded(embedded.Span, 1, destination, cancellationToken);
        await Assert.That(Hash(destination)).IsEqualTo(expected);
    }

    /// <summary>Checks a bounded arithmetic region whose final marker stops after its prefix.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The decoded pixel and marker validation assertions.</returns>
    [Test]
    public async Task DecodeEmbedded_BoundedArithmeticWithTerminalPrefix_MatchesReference(CancellationToken cancellationToken)
    {
        const int End = ArithmeticRegionEnd - 1;
        var standalone = await ReadFixture(ArithmeticFixture, cancellationToken);
        var expected = await ReadReference(cancellationToken);
        BinaryPrimitives.WriteUInt32BigEndian(standalone.AsSpan(RegionDataOffset - sizeof(uint)), ArithmeticDataLength - 1);
        var bare = standalone.AsMemory(FileHeader, End - FileHeader);
        var size = new ImageSize(Width, Height);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        _ = Jbig2Images.DecodeEmbedded(bare.Span, 1, destination, cancellationToken);
        await Assert.That(Hash(destination)).IsEqualTo(expected);

        standalone[End - 1] = 0;
        await Assert.That(() => Jbig2Images.DecodeEmbedded(bare.Span, 1, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects the marker pair before the end of a bounded entropy stream.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The interior-marker assertion.</returns>
    [Test]
    public async Task DecodeEmbedded_InteriorArithmeticMarker_IsRejected(CancellationToken cancellationToken)
    {
        const byte MarkerSuffix = 0xAC;
        const int Entropy = RegionDataOffset + SegmentPayloads.GenericHeaderLength + sizeof(ulong);
        var standalone = await ReadFixture(ArithmeticFixture, cancellationToken);
        standalone[Entropy] = byte.MaxValue;
        standalone[Entropy + 1] = MarkerSuffix;
        var bare = standalone.AsMemory(FileHeader, ArithmeticRegionEnd - FileHeader);
        var size = new ImageSize(Width, Height);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => Jbig2Images.DecodeEmbedded(bare.Span, 1, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks dictionary decoding and symbol placement against jbig2dec.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TextRegionWithRepeatedSymbolsMatchesReference(CancellationToken cancellationToken)
    {
        var source = await ReadFixture(TextFixture, cancellationToken);
        var expected = await File.ReadAllTextAsync(Fixture("jbig2-synthetic-text-rgba.sha256"), cancellationToken);
        var size = Jbig2Images.GetSize(source, 1, cancellationToken);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = Jbig2Images.Decode(source, 1, destination, cancellationToken);
        await Assert.That(decoded).IsEqualTo(new(Width, Height));
        await Assert.That(Hash(destination)).IsEqualTo(expected.Trim());
    }

    /// <summary>Checks that streaming doubly modified read stops on its byte-aligned end-of-block code before the region marker.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamingModifiedModifiedReadRegionRequiresAnEndOfBlockCode(CancellationToken cancellationToken)
    {
        const int WhiteWidth = 8;
        const int WhiteHeight = 2;
        const int FirstEndOfLineByte = 60;
        var encoded = Convert.FromHexString(
            "00000000300001000000130000000800000002000000000000000001000000000001260001FFFFFFFF000000080000000200000000000000000001C0040040000000000002");
        var size = new ImageSize(WhiteWidth, WhiteHeight);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(Jbig2Images.DecodeEmbedded(encoded, 1, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan().IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
        encoded[FirstEndOfLineByte] ^= 1;
        await Assert.That(() => Jbig2Images.DecodeEmbedded(encoded, 1, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the next header starts after the streaming region's marker and row count.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnknownLengthRegionEndsAtItsRowCount(CancellationToken cancellationToken)
    {
        const byte ImmediateGeneric = 38;
        const int TypeOffset = sizeof(uint);
        var original = await ReadFixture(ArithmeticFixture, cancellationToken);
        var expected = await ReadReference(cancellationToken);
        var changed = new byte[original.Length + sizeof(uint)];
        original.AsSpan(0, ArithmeticRegionEnd).CopyTo(changed);
        original.AsSpan(ArithmeticRegionEnd).CopyTo(changed.AsSpan(ArithmeticRegionEnd + sizeof(uint)));
        changed[RegionHeaderOffset + TypeOffset] = ImmediateGeneric;
        BinaryPrimitives.WriteUInt32BigEndian(changed.AsSpan(RegionDataOffset - sizeof(uint)), uint.MaxValue);
        BinaryPrimitives.WriteUInt32BigEndian(changed.AsSpan(ArithmeticRegionEnd), Height);
        var size = Jbig2Images.GetSize(changed, 1, cancellationToken);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        _ = Jbig2Images.Decode(changed, 1, destination, cancellationToken);
        await Assert.That(Hash(destination)).IsEqualTo(expected);

        changed[ArithmeticRegionEnd - 1] = 0;
        await Assert.That(() => Jbig2Images.GetSize(changed, 1, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an unknown striped page height is resolved from the final row, not the stripe maximum.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnknownPageHeightComesFromLastStripe(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString("000000003000010000001300000001FFFFFFFF0000000000000000018010000000013200010000000400000002");
        const int FinalHeight = 3;
        var expected = new ImageSize(1, FinalHeight);
        await Assert.That(Jbig2Images.GetEmbeddedSize(source, 1, cancellationToken)).IsEqualTo(expected);
    }

    /// <summary>Checks the extended reference count and a four-byte page association independently of the page decoder.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExtendedReferencesAdvanceToThePayload(CancellationToken cancellationToken)
    {
        const uint Number = 0x0001_0001;
        const byte Extension = 62;
        const uint Page = 0x0000_0401;
        const int PayloadOffset = 38;
        const int PayloadLength = sizeof(uint);
        const int ReferenceOffset = 10;
        const int ReferenceCount = 5;
        var source = Convert.FromHexString("000100017EE0000005000000000100000002000000030000000400010000000004010000000400000000");
        var reader = new Jbig2SegmentReader(source, true, cancellationToken);
        var first = reader.TryRead(out var segment, cancellationToken);
        var more = reader.TryRead(out _, cancellationToken);
        await Assert.That(first).IsTrue();
        await Assert.That(segment).IsEqualTo(new(Number, Extension, Page, PayloadOffset, PayloadLength, false, ReferenceOffset, ReferenceCount));
        await Assert.That(more).IsFalse();
    }

    /// <summary>Rejects truncated segments and permits an omitted sequential EOF segment.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EveryTruncatedSegmentPrefixIsRejected(CancellationToken cancellationToken)
    {
        var source = await ReadFixture(ArithmeticFixture, cancellationToken);
        var reader = new Jbig2SegmentReader(source, cancellationToken);
        var endOfPage = 0;
        while (reader.TryRead(out var segment, cancellationToken))
        {
            if (segment.Type == SegmentPayloads.EndOfPage)
            {
                endOfPage = segment.DataOffset;
            }
        }

        for (var length = 0; length < source.Length; length++)
        {
            var prefix = source.AsMemory(0, length);
            if (length == endOfPage)
            {
                await Assert.That(Jbig2Images.GetSize(prefix.Span, 1, cancellationToken)).IsEqualTo(new(Width, Height));
                continue;
            }

            await Assert.That(() => Jbig2Images.GetSize(prefix.Span, 1, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Mutates each arithmetic payload byte with deterministic bit flips and checks exception boundaries.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MutatedEntropyDoesNotEscapeDecodeBounds(CancellationToken cancellationToken)
    {
        const int AdaptiveAndFlags = 26;
        const int BitCount = 8;
        var source = await ReadFixture(ArithmeticFixture, cancellationToken);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        const int start = RegionDataOffset + AdaptiveAndFlags;
        var completed = 0;
        for (var position = start; position < ArithmeticRegionEnd; position++)
        {
            var original = source[position];
            for (var bit = 0; bit < BitCount; bit++)
            {
                source[position] = (byte)(original ^ (1 << bit));
                completed += DecodeBoundedMutation(source, output, size, cancellationToken);
            }

            source[position] = original;
        }

        await Assert.That(completed).IsEqualTo((ArithmeticRegionEnd - start) * BitCount);
    }

    /// <summary>Checks that the start of a metadata read observes cancellation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CancelledReadStopsBeforeParsing()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => Jbig2Images.GetSize([], 1, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Relocates the four headers in the fixture ahead of its two payloads.</summary>
    /// <param name="sequential">The sequential arithmetic fixture.</param>
    /// <returns>The equivalent random-access file.</returns>
    private static byte[] ToRandomAccess(ReadOnlySpan<byte> sequential)
    {
        const int HeaderCount = 4;
        var random = new byte[sequential.Length];
        sequential[..(FileHeader + SegmentHeader)].CopyTo(random);
        random[FileHeader - sizeof(uint) - 1] = 0;
        var offset = FileHeader + SegmentHeader;
        sequential.Slice(RegionHeaderOffset, SegmentHeader).CopyTo(random.AsSpan(offset));
        offset += SegmentHeader;
        sequential[ArithmeticRegionEnd..].CopyTo(random.AsSpan(offset));
        offset = FileHeader + (HeaderCount * SegmentHeader);
        sequential.Slice(FileHeader + SegmentHeader, PageDataLength).CopyTo(random.AsSpan(offset));
        sequential.Slice(RegionDataOffset, ArithmeticDataLength).CopyTo(random.AsSpan(offset + PageDataLength));
        return random;
    }

    /// <summary>Counts a bounded result, either successful decoding at the advertised size or a data error.</summary>
    /// <param name="source">The mutated fixture.</param>
    /// <param name="output">The fixed-size output buffer.</param>
    /// <param name="size">The expected size.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>One for an expected outcome, zero for an unexpected output size.</returns>
    private static int DecodeBoundedMutation(byte[] source, byte[] output, ImageSize size, CancellationToken cancellationToken)
    {
        try
        {
            return Jbig2Images.Decode(source, 1, output, cancellationToken) == size ? 1 : 0;
        }
        catch (InvalidDataException)
        {
            return 1;
        }
    }

    /// <summary>Reads an independently encoded example from a compact hex fixture.</summary>
    /// <param name="name">The fixture name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The JBIG2 file bytes.</returns>
    private static async Task<byte[]> ReadFixture(string name, CancellationToken cancellationToken) =>
        Convert.FromHexString((await File.ReadAllTextAsync(Fixture(name), cancellationToken)).Trim());

    /// <summary>Reads the expected red-green-blue-alpha SHA-256, independently obtained using jbig2dec.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>The reference hash.</returns>
    private static async Task<string> ReadReference(CancellationToken cancellationToken) =>
        (await File.ReadAllTextAsync(Fixture("jbig2-synthetic-rgba.sha256"), cancellationToken)).Trim();

    /// <summary>Finds a fixture next to the test assembly.</summary>
    /// <param name="name">The fixture name.</param>
    /// <returns>The fixture path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>Hashes the exact packed red-green-blue-alpha output.</summary>
    /// <param name="pixels">The decoded output.</param>
    /// <returns>The uppercase SHA-256.</returns>
    private static string Hash(ReadOnlySpan<byte> pixels) => Convert.ToHexString(SHA256.HashData(pixels));
}
