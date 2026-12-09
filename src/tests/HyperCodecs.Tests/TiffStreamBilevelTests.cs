// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks that seekable and memory TIFF readers agree on bilevel pixels and fax framing.</summary>
public sealed class TiffStreamBilevelTests
{
    /// <summary>The TIFF compression identifier for Group 3 fax.</summary>
    private const uint Group3 = 3;

    /// <summary>The TIFF compression identifier for Group 4 fax.</summary>
    private const uint Group4 = 4;

    /// <summary>The T4Options flag for uncompressed fax data.</summary>
    private const uint Literal = 0x02;

    /// <summary>The T4Options flag for fill before end-of-line codes.</summary>
    private const uint AlignedEndOfLine = 0x04;

    /// <summary>One T.6 black pixel followed by a complete early end-of-block marker.</summary>
    private const string EarlyGroup4 = "50010010";

    /// <summary>A one-dimensional T.4 row using the uncompressed extension.</summary>
    private const string LiteralGroup3 = "00100F1020";

    /// <summary>Checks valid tags and the white padding after an early EOFB on both entry points.</summary>
    /// <param name="width">The stored row width.</param>
    /// <param name="height">The declared height, which can exceed the number of Group 4 rows.</param>
    /// <param name="compression">The active CCITT compression.</param>
    /// <param name="options">The active TIFF fax options.</param>
    /// <param name="encoded">The strip's line codes in most significant bit-first hexadecimal.</param>
    /// <param name="pixels">The expected packed white-is-one rows in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels reading or decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(1, 3, Group4, 0U, EarlyGroup4, "008080")]
    [Arguments(1, 2, Group3, AlignedEndOfLine, "00011C00011C", "8080")]
    [Arguments(4, 1, Group3, Literal, LiteralGroup3, "E0")]
    [Arguments(4, 2, Group4, 0U, "03C20080", "F070")]
    [Arguments(1, 3, Group4, Literal, "03E040020020", "008080")]
    public async Task DecodeBilevel_FaxStrip_RespectsContainerFraming(
        int width,
        int height,
        uint compression,
        uint options,
        string encoded,
        string pixels,
        CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, height);
        var file = BuildFax(size, compression, options, Convert.FromHexString(encoded));
        var memory = new byte[size.BilevelByteCount];
        var streamed = new byte[size.BilevelByteCount];
        memory.AsSpan().Fill(byte.MaxValue);
        streamed.AsSpan().Fill(byte.MaxValue);
        await using var source = new MemoryStream(file, writable: false);

        await Assert.That(TiffImages.DecodeBilevel(file, 0, memory, cancellationToken)).IsEqualTo(size);
        await Assert.That(await TiffStreams.DecodeBilevelAsync(source, streamed, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(memory)).IsEqualTo(pixels);
        await Assert.That(Convert.ToHexString(streamed)).IsEqualTo(pixels);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Rejects a missing second marker word, unaligned EOL or option bits that conflict with the strip.</summary>
    /// <param name="width">The strip's declared width.</param>
    /// <param name="height">The strip's declared height.</param>
    /// <param name="compression">The active CCITT compression.</param>
    /// <param name="options">The active TIFF fax options.</param>
    /// <param name="encoded">The invalid strip bytes.</param>
    /// <param name="cancellationToken">Cancels reading or decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(1, 3, Group4, 0U, "50010000")]
    [Arguments(1, 1, Group3, AlignedEndOfLine, "0011C0")]
    [Arguments(4, 1, Group3, 0U, LiteralGroup3)]
    [Arguments(1, 3, Group4, 1U, EarlyGroup4)]
    [Arguments(1, 1, Group3, 8U, "0011C0")]
    public async Task DecodeBilevel_InvalidFaxFraming_Throws(
        int width,
        int height,
        uint compression,
        uint options,
        string encoded,
        CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, height);
        var file = BuildFax(size, compression, options, Convert.FromHexString(encoded));
        var output = new byte[size.BilevelByteCount];
        await using var source = new MemoryStream(file, writable: false);

        await Assert.That(() => TiffImages.DecodeBilevel(file, 0, output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(async () => await TiffStreams.DecodeBilevelAsync(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads an early Group 4 marker from a BigTIFF strip above four GiB without consuming the gap.</summary>
    /// <param name="cancellationToken">Cancels the sparse read.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task DecodeBilevelAsync_SparseFaxStrip_ReadsAboveFourGiB(CancellationToken cancellationToken)
    {
        const int Rows = 3;
        var size = new ImageSize(1, Rows);
        await using var source = new SparseBigTiffStream(Convert.FromHexString(EarlyGroup4), size, Group4);
        var output = new byte[size.BilevelByteCount];
        await Assert.That(await TiffStreams.DecodeBilevelAsync(source, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("008080");
    }

    /// <summary>Checks that streaming and memory decode the same first page of independent TIFF-FX files.</summary>
    /// <param name="fileName">The TIFF-FX fixture.</param>
    /// <param name="cancellationToken">Cancels fixture reads and streaming.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments("image-tiff-fx-f.tif")]
    [Arguments("image-tiff-fx-s.tif")]
    public async Task DecodeBilevelAsync_TiffCompressedXPage_MatchesPackedMemoryReader(string fileName, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
        var file = await File.ReadAllBytesAsync(path, cancellationToken);
        var size = TiffImages.GetSize(file, 0, cancellationToken);
        var expected = new byte[size.BilevelByteCount];
        var streamed = new byte[expected.Length];
        _ = TiffImages.DecodeBilevel(file, 0, expected, cancellationToken);
        await using var source = new MemoryStream(file, writable: false);

        await Assert.That(await TiffStreams.DecodeBilevelAsync(source, streamed, cancellationToken)).IsEqualTo(size);
        await Assert.That(streamed.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects a short destination after reading the directory and before reading pixels.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    [Test]
    public async Task DecodeBilevelAsync_ShortDestination_Throws(CancellationToken cancellationToken)
    {
        const int Rows = 3;
        var file = BuildFax(new(1, Rows), Group4, 0, Convert.FromHexString(EarlyGroup4));
        await using var source = new MemoryStream(file, writable: false);
        await Assert.That(async () => await TiffStreams.DecodeBilevelAsync(source, Memory<byte>.Empty, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Generates packed rows, strip or tile placement, polarity, fill order and PackBits framing.</summary>
    /// <param name="cancellationToken">Cancels sampling and decoding.</param>
    /// <returns>A task representing the asynchronous sampling.</returns>
    [Test]
    public async Task DecodeBilevelAsync_GeneratedStorage_MatchesEveryVisibleBit(CancellationToken cancellationToken)
    {
        const int Iterations = 80;
        var layouts = Gen.Select(
            Gen.Byte.Array[TiffBilevelFixture.Size.BilevelByteCount],
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            Gen.Bool,
            static (pixels, tiles, packed, white, leastSignificantBit) => new BilevelCase(pixels, tiles, packed, white, leastSignificantBit));
        await layouts.SampleAsync(sample => MatchesGeneratedAsync(sample, cancellationToken), iter: Iterations, threads: 1);
    }

    /// <summary>Streams one generated page and checks row padding and the destination suffix.</summary>
    /// <param name="sample">The generated raster and storage flags.</param>
    /// <param name="cancellationToken">Cancels streaming.</param>
    /// <returns>Whether the packed bytes matched the original raster.</returns>
    private static async Task<bool> MatchesGeneratedAsync(BilevelCase sample, CancellationToken cancellationToken)
    {
        var size = TiffBilevelFixture.Size;
        var stride = ImageSize.BilevelRowBytes(size.Width);
        var pixels = sample.Pixels;
        var padding = (stride * TiffSampleLayout.ByteBits) - size.Width;
        var mask = unchecked((byte)(byte.MaxValue << padding));
        for (var offset = stride - 1; offset < pixels.Length; offset += stride)
        {
            pixels[offset] &= mask;
        }

        var file = TiffBilevelFixture.Build(pixels, sample.Tiled, sample.PackBits, sample.WhiteIsZero, sample.LeastSignificantBitFirst);
        var output = new byte[pixels.Length + 1];
        output[^1] = byte.MaxValue;
        await using var stream = new MemoryStream(file, writable: false);
        return await TiffStreams.DecodeBilevelAsync(stream, output, cancellationToken).ConfigureAwait(false) == size
            && output.AsSpan(0, pixels.Length).SequenceEqual(pixels) && output[^1] == byte.MaxValue;
    }

    /// <summary>Builds a TIFF directory for one independent fax strip.</summary>
    /// <param name="size">The page dimensions.</param>
    /// <param name="compression">The TIFF compression number.</param>
    /// <param name="options">The option value written only to the active tag.</param>
    /// <param name="encoded">The complete strip bytes.</param>
    /// <returns>The TIFF file bytes.</returns>
    private static byte[] BuildFax(ImageSize size, uint compression, uint options, ReadOnlySpan<byte> encoded)
    {
        const uint Signature = 0x002A4949;
        const ushort Fields = 10;
        const int DirectoryOffset = sizeof(ulong);
        const int StripOffset = DirectoryOffset + sizeof(ushort) + (Fields * ClassicTiffFields.EntryBytes) + sizeof(uint);
        var result = new byte[StripOffset + encoded.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(result, Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(sizeof(uint)), DirectoryOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(DirectoryOffset), Fields);
        var entries = result.AsSpan(DirectoryOffset + sizeof(ushort));
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Width, TiffFieldType.Long, 1, (uint)size.Width);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Height, TiffFieldType.Long, 1, (uint)size.Height);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.BitsPerSample, TiffFieldType.Short, 1, 1);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Compression, TiffFieldType.Short, 1, compression);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.Photometric, TiffFieldType.Short, 1, (uint)TiffPhotometric.WhiteIsZero);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.FillOrder, TiffFieldType.Short, 1, 1);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.StripOffsets, TiffFieldType.Long, 1, StripOffset);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, (uint)size.Height);
        entries = ClassicTiffFields.WriteEntry(entries, TiffTag.StripByteCounts, TiffFieldType.Long, 1, (uint)encoded.Length);
        _ = ClassicTiffFields.WriteEntry(entries, compression == Group3 ? TiffTag.T4Options : TiffTag.T6Options, TiffFieldType.Long, 1, options);
        encoded.CopyTo(result.AsSpan(StripOffset));
        return result;
    }

    /// <summary>A generated packed page and its storage controls.</summary>
    /// <param name="Pixels">The source white-is-one pixels.</param>
    /// <param name="Tiled">Whether to write tiles instead of strips.</param>
    /// <param name="PackBits">Whether to compress rows using PackBits.</param>
    /// <param name="WhiteIsZero">Whether the stored page represents white with zero.</param>
    /// <param name="LeastSignificantBitFirst">Whether the stored bytes have reversed bit order.</param>
    private sealed record BilevelCase(byte[] Pixels, bool Tiled, bool PackBits, bool WhiteIsZero, bool LeastSignificantBitFirst);
}
