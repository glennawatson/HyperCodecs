// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks independent fax encodings, uncompressed modes and malformed blocks.</summary>
public sealed class CcittFaxTests
{
    /// <summary>The width of the Ghostscript fax and monochrome reference images.</summary>
    private const int FixtureWidth = 2641;

    /// <summary>The height of the Ghostscript fax and monochrome reference images.</summary>
    private const int FixtureHeight = 19;

    /// <summary>The byte offset of the sole strip in the Ghostscript TIFF Compression 2 fixture.</summary>
    private const int MhStripOffset = 302;

    /// <summary>The number of encoded bytes in the MH strip.</summary>
    private const int MhStripLength = 282;

    /// <summary>The fixture file containing byte-aligned modified Huffman rows.</summary>
    private const string ModifiedHuffmanFixture = "image-ccitt-huffman.tif";

    /// <summary>The fixture file containing one-dimensional Group 3 rows.</summary>
    private const string Group3Fixture = "ccitt-faxg3.ccitt";

    /// <summary>The fixture file containing mixed Group 3 rows.</summary>
    private const string Group3MixedFixture = "ccitt-faxg32d.ccitt";

    /// <summary>The fixture file containing Group 4 rows.</summary>
    private const string Group4Fixture = "ccitt-faxg4.ccitt";

    /// <summary>Compares a Ghostscript fax encoding with the packed samples from its independent PBM output.</summary>
    /// <param name="fileName">The fixture written by a Ghostscript fax or TIFF device.</param>
    /// <param name="compression">The scan-line coding used by the fixture.</param>
    /// <param name="cancellationToken">Cancels fixture loading and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ModifiedHuffmanFixture, CcittFaxCompression.ModifiedHuffman)]
    [Arguments(Group3Fixture, CcittFaxCompression.Group3OneDimensional)]
    [Arguments(Group3MixedFixture, CcittFaxCompression.Group3Mixed)]
    [Arguments(Group4Fixture, CcittFaxCompression.Group4)]
    public async Task Decode_GhostscriptFixture_MatchesPackedReference(string fileName, CcittFaxCompression compression, CancellationToken cancellationToken)
    {
        var encoded = await ReadFixture(fileName, compression, cancellationToken);
        var expected = await File.ReadAllTextAsync(FixturePath("ccitt-expected-packed.sha256"), cancellationToken);
        var options = new CcittFaxOptions(new(FixtureWidth, FixtureHeight), compression, false);
        var output = new byte[options.PackedByteCount];
        CcittFax.Decode(encoded.Span, output, options, cancellationToken);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Decodes independent raw Ghostscript fax streams through the PDF entry point.</summary>
    /// <param name="name">The Ghostscript fax stream.</param>
    /// <param name="encodingScheme">The PDF coding mode.</param>
    /// <param name="cancellationToken">Cancels fixture loading and decoding.</param>
    /// <returns>The row count and packed sample checks.</returns>
    [Test]
    [Arguments(Group3Fixture, 0)]
    [Arguments(Group3MixedFixture, 2)]
    [Arguments(Group4Fixture, -1)]
    public async Task DecodePdf_GhostscriptFixture_MatchesPackedReference(string name, int encodingScheme, CancellationToken cancellationToken)
    {
        var encoded = await File.ReadAllBytesAsync(FixturePath(name), cancellationToken);
        var expected = await File.ReadAllTextAsync(FixturePath("ccitt-expected-packed.sha256"), cancellationToken);
        var options = new CcittPdfFaxOptions(new(FixtureWidth, FixtureHeight), encodingScheme, encodingScheme >= 0, false, false, true);
        var output = new byte[options.PackedByteCount];
        var rows = CcittFax.DecodePdf(encoded, output, options, cancellationToken);
        await Assert.That(rows).IsEqualTo(FixtureHeight);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Reads least-significant-bit-first bytes without reversing the packed output.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ReversedHuffman_FollowsByteAlignedRows(CancellationToken cancellationToken)
    {
        const int width = 4;
        const int height = 2;
        ReadOnlySpan<byte> encoded = [0xAC, 0x06, 0x0D];
        var options = new CcittFaxOptions(new(width, height), CcittFaxCompression.ModifiedHuffman, true);
        var output = new byte[options.PackedByteCount];
        CcittFax.Decode(encoded, output, options, cancellationToken);
        await Assert.That(output[0]).IsEqualTo((byte)0xF0);
        await Assert.That(output[1]).IsEqualTo((byte)0);
    }

    /// <summary>Retains a reference change skipped by a three-column left vertical code.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed-row assertions.</returns>
    [Test]
    public async Task Decode_T6VerticalLeft_RetainsEarlierReferenceChange(CancellationToken cancellationToken)
    {
        const int width = 8;
        const int height = 2;

        // H(4,2), V(0), then VL(2), VL(3), V(0), V(0), V(0).
        ReadOnlySpan<byte> encoded = [0x37, 0xC2, 0x05, 0xC0];
        var options = new CcittFaxOptions(new(width, height), CcittFaxCompression.Group4, false);
        var output = new byte[options.PackedByteCount];
        CcittFax.Decode(encoded, output, options, cancellationToken);
        await Assert.That(output[0]).IsEqualTo((byte)0x0C);
        await Assert.That(output[1]).IsEqualTo((byte)0x2C);
    }

    /// <summary>Reads the T.4 one-dimensional uncompressed extension and its exit tag.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_T4Uncompressed_WritesLiteralSamples(CancellationToken cancellationToken)
    {
        const int width = 4;
        ReadOnlySpan<byte> encoded = [0x00, 0x10, 0x0F, 0x10, 0x20];
        var options = new CcittFaxOptions(new(width, 1), CcittFaxCompression.Group3OneDimensional, false);
        var output = new byte[options.PackedByteCount];
        CcittFax.Decode(encoded, output, options, cancellationToken);
        await Assert.That(output[0]).IsEqualTo((byte)0x10);
    }

    /// <summary>Continues an uncompressed pixel pattern across T.6 scan lines.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_T6Uncompressed_SplitsPixelPatternAtRowBoundary(CancellationToken cancellationToken)
    {
        const int width = 4;
        const int height = 2;
        ReadOnlySpan<byte> encoded = [0x03, 0xC2, 0x00, 0x80];
        var options = new CcittFaxOptions(new(width, height), CcittFaxCompression.Group4, false);
        var output = new byte[options.PackedByteCount];
        CcittFax.Decode(encoded, output, options, cancellationToken);
        await Assert.That(output[0]).IsEqualTo((byte)0);
        await Assert.That(output[1]).IsEqualTo((byte)0x80);
    }

    /// <summary>Reads the exit code that follows the last uncompressed pixel of the last row.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_T6UncompressedExitAfterLastRow_ReadsExit(CancellationToken cancellationToken)
    {
        const int width = 8;

        // Literal, five white, two white and one black, then the exit.
        ReadOnlySpan<byte> encoded = [0x03, 0xC1, 0x20, 0x40];
        var options = new CcittFaxOptions(new(width, 1), CcittFaxCompression.Group4, false);
        var output = new byte[options.PackedByteCount];
        CcittFax.Decode(encoded, output, options, cancellationToken);
        await Assert.That(output[0]).IsEqualTo((byte)1);
    }

    /// <summary>Rejects a destination that overlaps the coded block.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OverlappingDestination_Throws(CancellationToken cancellationToken)
    {
        var options = new CcittFaxOptions(new(1, 1), CcittFaxCompression.Group4, false);
        var shared = new byte[2];
        await Assert.That(() => CcittFax.Decode(shared, shared, options, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Stops at the byte boundary after the two T.6 marker codewords.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeModifiedModifiedRead_ValidMarker_ReturnsFollowingByteOffset(CancellationToken cancellationToken)
    {
        const int markerEnd = 4;
        ReadOnlySpan<byte> encoded = [0x80, 0x08, 0x00, 0x80, 0xF1];
        var output = new byte[1];
        var offset = CcittFax.DecodeModifiedModifiedRead(encoded, output, new(1, 1), true, cancellationToken);
        await Assert.That(offset).IsEqualTo(markerEnd);
        await Assert.That(output[0]).IsEqualTo((byte)0);
    }

    /// <summary>Rejects nonzero alignment padding after a T.6 end marker.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeModifiedModifiedRead_NonzeroPadding_RejectsBlock(CancellationToken cancellationToken)
    {
        byte[] encoded = [0x80, 0x08, 0x00, 0x81];
        var output = new byte[1];
        await Assert.That(() => CcittFax.DecodeModifiedModifiedRead(encoded, output, new(1, 1), true, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects the T.6 uncompressed extension forbidden by JBIG2.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeModifiedModifiedRead_UncompressedMode_RejectsBlock(CancellationToken cancellationToken)
    {
        const int width = 4;
        const int height = 2;
        byte[] encoded = [0x03, 0xC2, 0x00, 0x80];
        var output = new byte[height];
        await Assert.That(() => CcittFax.DecodeModifiedModifiedRead(encoded, output, new(width, height), false, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a terminating code that would write beyond the declared width.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RunExceedsWidth_RejectsBlock(CancellationToken cancellationToken)
    {
        byte[] encoded = [0xB0];
        var output = new byte[1];
        var options = new CcittFaxOptions(new(1, 1), CcittFaxCompression.ModifiedHuffman, false);
        await Assert.That(() => CcittFax.Decode(encoded, output, options, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a row whose declared pixels cannot be decoded from its shortened input.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedHuffmanCode_RejectsBlock(CancellationToken cancellationToken)
    {
        const int width = 4;
        byte[] encoded = [0x35];
        var output = new byte[1];
        var options = new CcittFaxOptions(new(width, 1), CcittFaxCompression.ModifiedHuffman, false);
        await Assert.That(() => CcittFax.Decode(encoded, output, options, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Mutates and truncates valid fax codes with a fixed seed and checks the output boundary.</summary>
    /// <param name="fileName">The starting fax block to mutate.</param>
    /// <param name="compression">The coding rules to fuzz.</param>
    /// <param name="cancellationToken">Cancels the fuzz cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ModifiedHuffmanFixture, CcittFaxCompression.ModifiedHuffman)]
    [Arguments(Group3Fixture, CcittFaxCompression.Group3OneDimensional)]
    [Arguments(Group3MixedFixture, CcittFaxCompression.Group3Mixed)]
    [Arguments(Group4Fixture, CcittFaxCompression.Group4)]
    public async Task Decode_FuzzedInput_StaysWithinPackedOutput(string fileName, CcittFaxCompression compression, CancellationToken cancellationToken)
    {
        const int attempts = 512;
        const int seed = 14_509;
        const int mutationKinds = 2;
        const byte guard = 0xAD;
        var encoded = await ReadFixture(fileName, compression, cancellationToken);
        var random = new SeededRandom(seed);
        var options = new CcittFaxOptions(new(FixtureWidth, FixtureHeight), compression, false);
        var input = new byte[encoded.Length];
        var output = new byte[options.PackedByteCount + 1];
        output[^1] = guard;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            encoded.Span.CopyTo(input);
            var offset = random.Next(input.Length);
            input[offset] ^= (byte)(1 << random.Next(FaxBits.BitsPerByte));
            var length = random.Next(mutationKinds) == 0 ? input.Length : random.Next(input.Length);
            DecodeFuzzCase(input.AsSpan(0, length), output, options, cancellationToken);
        }

        await Assert.That(output[^1]).IsEqualTo(guard);
    }

    /// <summary>Loads one independently encoded fax block.</summary>
    /// <param name="fileName">The enclosing fixture file.</param>
    /// <param name="compression">The fixture coding, including whether it is wrapped in TIFF.</param>
    /// <param name="cancellationToken">Cancels reading the fixture.</param>
    /// <returns>The encoded fax bytes without enclosing TIFF metadata.</returns>
    private static async Task<ReadOnlyMemory<byte>> ReadFixture(string fileName, CcittFaxCompression compression, CancellationToken cancellationToken)
    {
        var file = await File.ReadAllBytesAsync(FixturePath(fileName), cancellationToken);
        return compression == CcittFaxCompression.ModifiedHuffman ? file.AsMemory(MhStripOffset, MhStripLength) : file;
    }

    /// <summary>Resolves an encoded fixture or its expected checksum.</summary>
    /// <param name="fileName">The file copied into the test output directory.</param>
    /// <returns>The absolute path to the fixture.</returns>
    private static string FixturePath(string fileName) => Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    /// <summary>Ignores invalid fax blocks but lets unexpected exceptions fail the fuzz test.</summary>
    /// <param name="source">A single random input.</param>
    /// <param name="destination">The output followed by a canary byte.</param>
    /// <param name="options">The fax coding mode and dimensions.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeFuzzCase(ReadOnlySpan<byte> source, Span<byte> destination, CcittFaxOptions options, CancellationToken cancellationToken)
    {
        try
        {
            CcittFax.Decode(source, destination, options, cancellationToken);
        }
        catch (InvalidDataException)
        {
            // Invalid framing and codewords are an expected fuzz result.
            return;
        }
    }
}
