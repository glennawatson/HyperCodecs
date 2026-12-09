// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Verifies the TIFF-FX wire layout and lossless packing of both written profiles.</summary>
public sealed class TiffFaxEncoderTests
{
    /// <summary>The standard letter or A4 page width.</summary>
    private const int StandardWidth = 1_728;

    /// <summary>The 400 dpi letter or A4 page width.</summary>
    private const int HighWidth = 3_456;

    /// <summary>The ITU metric equivalent horizontal density represented in samples per inch.</summary>
    private const uint HorizontalDotsPerInch = 204;

    /// <summary>The fine vertical density represented in scanlines per inch.</summary>
    private const uint FineDotsPerInch = 196;

    /// <summary>The square high density represented in samples per inch.</summary>
    private const uint HighDotsPerInch = 400;

    /// <summary>The widest generated fax page has no padding bits between rows.</summary>
    private const int RowBytes = StandardWidth / FaxBits.BitsPerByte;

    /// <summary>The fixed seed for generated packed scanlines.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of bounded generated fax pages.</summary>
    private const int GeneratedCases = 48;

    /// <summary>The largest number of rows in each generated case.</summary>
    private const int MaximumGeneratedRows = 12;

    /// <summary>Checks exact RFC 3949 fields and fax codewords for a one-row white page.</summary>
    /// <param name="profile">The write profile under test.</param>
    /// <param name="compression">The expected inline Compression value, in hexadecimal.</param>
    /// <param name="fillOrder">The expected inline FillOrder value, in hexadecimal.</param>
    /// <param name="optionsTag">The expected T4Options or T6Options tag, in hexadecimal.</param>
    /// <param name="strip">The expected compressed strip, in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes after checking the encoded file.</returns>
    [Test]
    [Arguments(TiffFaxProfile.Minimal, "03000000", "02000000", "2401", "00289B15")]
    [Arguments(TiffFaxProfile.Extended, "04000000", "01000000", "2501", "80080080")]
    public async Task Encode_WhiteRow_WritesExactFaxDirectoryAndStrip(
        TiffFaxProfile profile,
        string compression,
        string fillOrder,
        string optionsTag,
        string strip,
        CancellationToken cancellationToken)
    {
        // For T.4 this is EOL, white make-up 1728 and white termination 0; T.6 uses vertical zero and EOFB.
        var expected = "49492A00080000001000"
            + "FE0004000100000002000000"
            + "0001040001000000C0060000"
            + "010104000100000001000000"
            + "020103000100000001000000"
            + $"0301030001000000{compression}"
            + "060103000100000000000000"
            + $"0A01030001000000{fillOrder}"
            + "1101040001000000DE000000"
            + "150103000100000001000000"
            + "160104000100000001000000"
            + "170104000100000004000000"
            + "1A01050001000000CE000000"
            + "1B01050001000000D6000000"
            + $"{optionsTag}04000100000000000000"
            + "280103000100000002000000"
            + "290103000200000000000100"
            + "00000000"
            + "CC00000001000000C400000001000000"
            + strip;
        var output = new ArrayBufferWriter<byte>();
        var page = new TiffFaxPageSource(new byte[RowBytes], new(StandardWidth, 1), HorizontalDotsPerInch, FineDotsPerInch);
        TiffFaxImages.Encode([page], profile, output, cancellationToken);
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo(expected);
    }

    /// <summary>Checks that mixed page sizes remain addressable after word-aligning an odd-length strip.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after checking both pages.</returns>
    [Test]
    public async Task Encode_TwoPagesAfterExistingBytes_LinksTheirFileRelativeDirectories(CancellationToken cancellationToken)
    {
        const int firstHeight = 9;
        const int secondHeight = 2;
        const int firstLinkPosition = 202;
        const int firstStripEnd = 227;
        const uint secondDirectory = 228;
        const int pageCount = 2;
        var first = new TiffFaxPageSource(new byte[RowBytes * firstHeight], new(StandardWidth, firstHeight), HorizontalDotsPerInch, FineDotsPerInch);
        var second = new TiffFaxPageSource(new byte[(HighWidth / FaxBits.BitsPerByte) * secondHeight], new(HighWidth, secondHeight), HighDotsPerInch, HighDotsPerInch);
        var output = new ArrayBufferWriter<byte>();
        output.GetSpan(1)[0] = byte.MaxValue;
        output.Advance(1);
        TiffFaxImages.Encode([first, second], TiffFaxProfile.Extended, output, cancellationToken);
        var document = output.WrittenMemory[1..];
        var next = BinaryPrimitives.ReadUInt32LittleEndian(document.Span[firstLinkPosition..]);
        await Assert.That(output.WrittenSpan[0]).IsEqualTo(byte.MaxValue);
        await Assert.That(next).IsEqualTo(secondDirectory);
        await Assert.That(document.Span[firstStripEnd]).IsEqualTo((byte)0);
        await Assert.That(TiffFaxImages.GetPageCount(document.Span, cancellationToken)).IsEqualTo(pageCount);
        await Assert.That(RoundTrips(first, document, 0, cancellationToken)).IsTrue();
        await Assert.That(RoundTrips(second, document, 1, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that a second strip starts fresh after the first strip grows the rented buffer.</summary>
    /// <param name="profile">The write profile under test.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after checking both pages.</returns>
    [Test]
    [Arguments(TiffFaxProfile.Minimal)]
    [Arguments(TiffFaxProfile.Extended)]
    public async Task Encode_LargeStripThenShortStrip_RoundTripsBothPages(TiffFaxProfile profile, CancellationToken cancellationToken)
    {
        const int densePageHeight = 128;
        const int minimumDocumentSize = 16_384;
        const byte evenRowPattern = 0b1010_1010;
        const byte oddRowPattern = 0b0101_0101;
        var pixels = new byte[RowBytes * densePageHeight];
        for (var row = 0; row < densePageHeight; row++)
        {
            pixels.AsSpan(row * RowBytes, RowBytes).Fill((row & 1) == 0 ? evenRowPattern : oddRowPattern);
        }

        var first = new TiffFaxPageSource(pixels, new(StandardWidth, densePageHeight), HorizontalDotsPerInch, FineDotsPerInch);
        var second = new TiffFaxPageSource(new byte[RowBytes], new(StandardWidth, 1), HorizontalDotsPerInch, FineDotsPerInch);
        var output = new ArrayBufferWriter<byte>();

        TiffFaxImages.Encode([first, second], profile, output, cancellationToken);

        await Assert.That(output.WrittenCount).IsGreaterThan(minimumDocumentSize);
        await Assert.That(RoundTrips(first, output.WrittenMemory, 0, cancellationToken)).IsTrue();
        await Assert.That(RoundTrips(second, output.WrittenMemory, 1, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that an invalid later page does not leave an incomplete document on the writer.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task that completes after checking the failed write.</returns>
    [Test]
    public async Task Encode_InvalidLaterPage_LeavesWriterUnchanged(CancellationToken cancellationToken)
    {
        var page = new TiffFaxPageSource(new byte[RowBytes], new(StandardWidth, 1), HorizontalDotsPerInch, FineDotsPerInch);
        var invalid = page with { HorizontalDotsPerInch = 1 };
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => TiffFaxImages.Encode([page, invalid], TiffFaxProfile.Minimal, output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that cancellation at the entry point leaves the writer untouched.</summary>
    /// <returns>A task that completes after checking the cancelled write.</returns>
    [Test]
    public async Task Encode_CancelledAtEntry_LeavesWriterUnchanged()
    {
        var page = new TiffFaxPageSource(new byte[RowBytes], new(StandardWidth, 1), HorizontalDotsPerInch, FineDotsPerInch);
        var output = new ArrayBufferWriter<byte>();
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => TiffFaxImages.Encode([page], TiffFaxProfile.Minimal, output, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Round-trips generated packed rows in both fax profiles without losing black pixels or polarity.</summary>
    /// <param name="profile">The write profile under test.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding of cases.</param>
    /// <returns>A task that completes after checking the generated cases.</returns>
    [Test]
    [Arguments(TiffFaxProfile.Minimal)]
    [Arguments(TiffFaxProfile.Extended)]
    public Task Encode_GeneratedPackedRows_RoundTripsEveryPixel(TiffFaxProfile profile, CancellationToken cancellationToken) =>
        Gen.Int[1, MaximumGeneratedRows]
            .SelectMany(static height => Gen.Byte.Array[RowBytes * height].Select(pixels =>
                new TiffFaxPageSource(pixels, new(StandardWidth, height), HorizontalDotsPerInch, FineDotsPerInch)))
            .SampleAsync(page => AssertRoundTripAsync(page, profile, cancellationToken), seed: Seed, iter: GeneratedCases, threads: 1);

    /// <summary>Checks one generated packed fax page with the public API.</summary>
    /// <param name="page">The generated source page.</param>
    /// <param name="profile">The write profile under test.</param>
    /// <param name="cancellationToken">Cancels the round trip.</param>
    /// <returns>A task that completes after checking every pixel.</returns>
    private static async Task AssertRoundTripAsync(TiffFaxPageSource page, TiffFaxProfile profile, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        TiffFaxImages.Encode([page], profile, destination, cancellationToken);
        await Assert.That(RoundTrips(page, destination.WrittenMemory, 0, cancellationToken)).IsTrue();
    }

    /// <summary>Decodes one page and verifies the samples against the original packed bits.</summary>
    /// <param name="page">The expected dimensions and pixels.</param>
    /// <param name="document">The complete encoded fax document.</param>
    /// <param name="index">The page index to decode.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>True if the expected packed bitmap and decoded opaque pixels match.</returns>
    private static bool RoundTrips(in TiffFaxPageSource page, ReadOnlyMemory<byte> document, int index, CancellationToken cancellationToken)
    {
        var redGreenBlueAlpha = new byte[page.Size.RedGreenBlueAlphaByteCount];
        return TiffFaxImages.Decode(document, index, redGreenBlueAlpha, cancellationToken) == page.Size
            && MatchesPacked(page.Pixels.Span, redGreenBlueAlpha);
    }

    /// <summary>Checks the colour and opacity of every unpacked pixel.</summary>
    /// <param name="packed">The original byte-aligned rows.</param>
    /// <param name="redGreenBlueAlpha">The decoded red-green-blue-alpha pixels.</param>
    /// <returns>True if each original bit maps to the correct opaque pixel.</returns>
    private static bool MatchesPacked(ReadOnlySpan<byte> packed, ReadOnlySpan<byte> redGreenBlueAlpha)
    {
        const int Blue = 2;
        const int Alpha = 3;
        const int HighBit = 0x80;
        for (var pixel = 0; pixel < redGreenBlueAlpha.Length / ImageSize.PixelBytes; pixel++)
        {
            var packedByte = packed[pixel / FaxBits.BitsPerByte];
            var luminance = (packedByte & (HighBit >> (pixel & FaxBits.ByteMask))) == 0 ? byte.MaxValue : (byte)0;
            var sample = redGreenBlueAlpha[(pixel * ImageSize.PixelBytes)..];
            if (sample[0] != luminance || sample[1] != luminance || sample[Blue] != luminance || sample[Alpha] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }
}
