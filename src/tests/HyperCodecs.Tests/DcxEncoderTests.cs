// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks DCX directory words and independently constructed indexed PCX pages.</summary>
public sealed class DcxEncoderTests
{
    /// <summary>The number of words in the fixed DCX directory.</summary>
    private const int PageLimit = 1024;

    /// <summary>The DCX signature and full directory occupy these bytes.</summary>
    private const int HeaderBytes = 4100;

    /// <summary>The fixed PCX header length.</summary>
    private const int PcxHeaderBytes = 128;

    /// <summary>The width of the hand-written indexed PCX pages.</summary>
    private const int PageWidth = 2;

    /// <summary>The number of bytes in one encoded row run.</summary>
    private const int RunBytes = 2;

    /// <summary>The number of bytes in a VGA palette entry.</summary>
    private const int PaletteEntryBytes = 3;

    /// <summary>The number of bytes in the marker and VGA palette.</summary>
    private const int PaletteBytes = 1 + ((byte.MaxValue + 1) * PaletteEntryBytes);

    /// <summary>The maximum generated page height.</summary>
    private const int HeightVariations = 7;

    /// <summary>Checks the ordinary image writer can produce a complete single-page DCX.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeSinglePage_FromPixels_RoundTripsColour(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        var writer = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(".dcx", Convert.FromHexString("C0123400"), size, writer, cancellationToken);
        var decoded = ImageDecoders.Load(writer.WrittenMemory, cancellationToken);

        await Assert.That(DcxImages.GetPageCount(writer.WrittenSpan, cancellationToken)).IsEqualTo(1);
        await Assert.That(decoded.Size).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(decoded.Pixels.Span)).IsEqualTo("C01234FF");
    }

    /// <summary>Verifies the little-endian offsets, zero terminator and untouched page bytes with a prefixed writer.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TwoPages_AppendsExactDirectoryAndPayloads(CancellationToken cancellationToken)
    {
        const byte Prefix = 0x9B;
        const byte FirstColour = 0x14;
        const byte SecondColour = 0x91;
        const int SecondHeight = 2;
        const uint Signature = 0x3ADE68B1;
        var first = MakeIndexedPage(FirstColour, 1);
        var second = MakeIndexedPage(SecondColour, SecondHeight);
        var output = new ArrayBufferWriter<byte>();
        output.GetSpan(1)[0] = Prefix;
        output.Advance(1);

        DcxImages.Encode([first, second], output, cancellationToken);

        var encoded = output.WrittenMemory[1..];
        var secondOffset = HeaderBytes + first.Length;
        const int SecondWord = sizeof(uint) + sizeof(uint);
        const int ZeroWordsStart = SecondWord + sizeof(uint);
        await Assert.That(output.WrittenSpan[0]).IsEqualTo(Prefix);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(encoded.Span)).IsEqualTo(Signature);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(encoded.Span[sizeof(uint)..])).IsEqualTo((uint)HeaderBytes);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(encoded.Span[SecondWord..])).IsEqualTo((uint)secondOffset);
        await Assert.That(encoded.Span[ZeroWordsStart..HeaderBytes].ContainsAnyExcept((byte)0)).IsFalse();
        await Assert.That(encoded.Span[HeaderBytes..secondOffset].SequenceEqual(first)).IsTrue();
        await Assert.That(encoded.Span[secondOffset..].SequenceEqual(second)).IsTrue();
    }

    /// <summary>Checks changing page counts, palette entries and offsets with generated pages.</summary>
    /// <param name="cancellationToken">Cancels sampling and codec operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedIndexedPages_PreservesPageOrderAndColours(CancellationToken cancellationToken)
    {
        const int Samples = 80;
        const int MaximumGeneratedPages = 12;
        const string Seed = "0N0XIzNsQ0O2";
        await Gen.Byte.Array[1, MaximumGeneratedPages]
            .SampleAsync(colours => AssertRoundTripAsync(colours, cancellationToken), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Checks that all 1024 entries are written when every offset word is needed.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MaximumPageCount_WritesLastOffset(CancellationToken cancellationToken)
    {
        var page = MakeIndexedPage(0, 1);
        var pages = new ReadOnlyMemory<byte>[PageLimit];
        Array.Fill(pages, (ReadOnlyMemory<byte>)page);
        var output = new ArrayBufferWriter<byte>(HeaderBytes + (page.Length * PageLimit));

        DcxImages.Encode(pages, output, cancellationToken);

        var lastOffset = HeaderBytes + (page.Length * (PageLimit - 1));
        await Assert.That(DcxImages.GetPageCount(output.WrittenSpan, cancellationToken)).IsEqualTo(PageLimit);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(output.WrittenSpan[(HeaderBytes - sizeof(uint))..])).IsEqualTo((uint)lastOffset);
        await Assert.That(output.WrittenSpan[lastOffset..].SequenceEqual(page)).IsTrue();
    }

    /// <summary>Rejects page counts that cannot form a DCX directory.</summary>
    /// <param name="count">The number of input pages.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(PageLimit + 1)]
    public async Task Encode_PageCountOutsideDirectoryRange_DoesNotWrite(int count, CancellationToken cancellationToken)
    {
        var pages = new ReadOnlyMemory<byte>[count];
        var output = new ArrayBufferWriter<byte>();

        await Assert.That(() => DcxImages.Encode(pages, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects directory offset overflow without reserving any output space.</summary>
    /// <param name="cancellationToken">Cancels preflight validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PageOffsetExceedsUInt32_DoesNotRequestOutput(CancellationToken cancellationToken)
    {
        const int PageBytes = (int)(uint.MaxValue / (PageLimit - 1)) + 1;
        var largePage = new byte[PageBytes];
        MakeIndexedPage(0, 1).CopyTo(largePage, 0);
        var pages = new ReadOnlyMemory<byte>[PageLimit];
        Array.Fill(pages, (ReadOnlyMemory<byte>)largePage);
        var output = new UnusedWriter();

        await Assert.That(() => DcxImages.Encode(pages, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects malformed and truncated later headers before writing the first page.</summary>
    /// <param name="truncated">Whether to remove the payload rather than damage the signature.</param>
    /// <param name="cancellationToken">Cancels preflight validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_InvalidLaterPcx_DoesNotWrite(bool truncated, CancellationToken cancellationToken)
    {
        var first = MakeIndexedPage(0, 1);
        var invalid = MakeIndexedPage(1, 1);
        var second = invalid.AsMemory(0, truncated ? PcxHeaderBytes : invalid.Length);
        if (!truncated)
        {
            invalid[0] = 0;
        }

        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => DcxImages.Encode([first, second], output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects a cancelled call before writing the directory.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_DoesNotWrite()
    {
        var output = new ArrayBufferWriter<byte>();
        var page = MakeIndexedPage(0, 1);
        var token = new CancellationToken(canceled: true);

        await Assert.That(() => DcxImages.Encode([page], output, token)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Decodes and checks every RGBA sample in a generated file.</summary>
    /// <param name="colours">One palette index and red sample per page.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(byte[] colours, CancellationToken cancellationToken)
    {
        var pages = new ReadOnlyMemory<byte>[colours.Length];
        for (var index = 0; index < colours.Length; index++)
        {
            pages[index] = MakeIndexedPage(colours[index], 1 + (index % HeightVariations));
        }

        var output = new ArrayBufferWriter<byte>();
        DcxImages.Encode(pages, output, cancellationToken);
        await Assert.That(DcxImages.GetPageCount(output.WrittenSpan, cancellationToken)).IsEqualTo(pages.Length);
        var pixels = new byte[new ImageSize(PageWidth, HeightVariations).RedGreenBlueAlphaByteCount];
        for (var index = 0; index < pages.Length; index++)
        {
            var expectedSize = new ImageSize(PageWidth, 1 + (index % HeightVariations));
            var size = DcxImages.Decode(output.WrittenMemory, index, pixels, cancellationToken);
            await Assert.That(size).IsEqualTo(expectedSize);
            await Assert.That(MatchesColour(pixels.AsSpan(0, size.RedGreenBlueAlphaByteCount), colours[index])).IsTrue();
        }
    }

    /// <summary>Checks that a page contains only the selected opaque palette entry.</summary>
    /// <param name="pixels">Packed RGBA8 pixels.</param>
    /// <param name="colour">The expected red sample.</param>
    /// <returns>Whether all pixels match.</returns>
    private static bool MatchesColour(ReadOnlySpan<byte> pixels, byte colour)
    {
        const uint OpaqueOtherSamples = 0xFF000000;
        var expected = OpaqueOtherSamples | colour;
        for (var position = 0; position < pixels.Length; position += sizeof(uint))
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(pixels[position..]) != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Builds a two-pixel-wide ZSoft version 5 page with one run per scanline and a VGA palette.</summary>
    /// <param name="colour">The palette index of every pixel and its red sample.</param>
    /// <param name="height">The number of scanlines.</param>
    /// <returns>The complete PCX page.</returns>
    private static byte[] MakeIndexedPage(byte colour, int height)
    {
        const byte Manufacturer = 0x0A;
        const byte Version5 = 5;
        const int EncodingOffset = 2;
        const int BitDepthOffset = 3;
        const byte IndexBits = 8;
        const int RightOffset = 8;
        const int BottomOffset = 10;
        const int PlanesOffset = 65;
        const int BytesPerLineOffset = 66;
        const int PaletteInformationOffset = 68;
        const byte RunFlag = 0xC0;
        const byte PaletteMarker = 0x0C;
        var paletteStart = PcxHeaderBytes + (height * RunBytes);
        var page = new byte[paletteStart + PaletteBytes];
        page[0] = Manufacturer;
        page[1] = Version5;
        page[EncodingOffset] = 1;
        page[BitDepthOffset] = IndexBits;
        page[RightOffset] = PageWidth - 1;
        page[BottomOffset] = (byte)(height - 1);
        page[PlanesOffset] = 1;
        page[BytesPerLineOffset] = PageWidth;
        page[PaletteInformationOffset] = 1;

        for (var offset = PcxHeaderBytes; offset < paletteStart; offset += RunBytes)
        {
            page[offset] = RunFlag | PageWidth;
            page[offset + 1] = colour;
        }

        page[paletteStart] = PaletteMarker;
        page[paletteStart + 1 + (colour * PaletteEntryBytes)] = colour;
        return page;
    }

    /// <summary>A writer that fails if the encoder accesses it before validation finishes.</summary>
    private sealed class UnusedWriter : IBufferWriter<byte>
    {
        /// <summary>The failure raised if validation writes a byte.</summary>
        private const string OutputAccessed = "The writer must not be accessed.";

        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">The writer must not be accessed.</exception>
        void IBufferWriter<byte>.Advance(int count) => throw new InvalidOperationException(OutputAccessed);

        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">The writer must not be accessed.</exception>
        Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => throw new InvalidOperationException(OutputAccessed);

        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">The writer must not be accessed.</exception>
        Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) => throw new InvalidOperationException(OutputAccessed);
    }
}
