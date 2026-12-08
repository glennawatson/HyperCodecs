// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using HyperCodecs.Checksums;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks PNG sample, scanline and IDAT rules from W3C PNG Second Edition.</summary>
public sealed class PngImageTests
{
    /// <summary>The number of samples in each deterministic mutation run.</summary>
    private const int FuzzSamples = 128;

    /// <summary>The time limit for each mutation test, in milliseconds.</summary>
    private const int FuzzTimeoutMilliseconds = 30_000;

    /// <summary>The dimensions of a two-sample row.</summary>
    private static readonly ImageSize TwoPixels = new(2, 1);

    /// <summary>Checks the pixel bytes for each colour type and bit depth permitted by section 11.2.2.</summary>
    /// <param name="depth">The number of bits per sample or index.</param>
    /// <param name="color">The PNG colour type.</param>
    /// <param name="row">The filtered scanline bytes, in hexadecimal.</param>
    /// <param name="expected">The expected RGBA8 bytes, in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, PngHeader.Gray, "007F", "000000FFFFFFFFFF")]
    [Arguments(2, PngHeader.Gray, "006F", "555555FFAAAAAAFF")]
    [Arguments(4, PngHeader.Gray, "001E", "111111FFEEEEEEFF")]
    [Arguments(8, PngHeader.Gray, "00017F", "010101FF7F7F7FFF")]
    [Arguments(16, PngHeader.Gray, "000000FF00", "000000FFFEFEFEFF")]
    [Arguments(1, PngHeader.Indexed, "007F", "11223380AABBCCFF")]
    [Arguments(2, PngHeader.Indexed, "001F", "11223380AABBCCFF")]
    [Arguments(4, PngHeader.Indexed, "0001", "11223380AABBCCFF")]
    [Arguments(8, PngHeader.Indexed, "000001", "11223380AABBCCFF")]
    [Arguments(8, PngHeader.GrayAlpha, "0011447788", "1111114477777788")]
    [Arguments(16, PngHeader.GrayAlpha, "001111444477778888", "1111114477777788")]
    [Arguments(8, PngHeader.RedGreenBlue, "00112233778899", "112233FF778899FF")]
    [Arguments(16, PngHeader.RedGreenBlue, "00111122223333777788889999", "112233FF778899FF")]
    [Arguments(8, PngHeader.RedGreenBlueAlpha, "0011223344778899AA", "11223344778899AA")]
    [Arguments(16, PngHeader.RedGreenBlueAlpha, "001111222233334444777788889999AAAA", "11223344778899AA")]
    public async Task Decode_ValidSampleLayouts_MatchesRedGreenBlueAlpha(int depth, int color, string row, string expected, CancellationToken cancellationToken)
    {
        var mode = new PngHeader(TwoPixels, depth, color, Interlaced: false);
        await using var source = OpenPng(mode);
        if (color == PngHeader.Indexed)
        {
            WriteChunk(source, PngChunk.Palette, [0x11, 0x22, 0x33, 0xAA, 0xBB, 0xCC]);
            WriteChunk(source, PngChunk.Transparency, [0x80]);
        }

        var wire = Convert.FromHexString(row);
        WriteChunk(source, PngChunk.ImageData, Compress(wire));
        var redGreenBlueAlpha = Convert.FromHexString(expected);
        await AssertImageAsync(source, TwoPixels, redGreenBlueAlpha, cancellationToken);
        var encoded = source.GetBuffer().AsMemory(0, (int)source.Length);
        var packed = PngDecoder.OpenPacked(encoded, cancellationToken);
        var native = new byte[(int)packed.RowBytes];
        packed.Decode(native, cancellationToken);
        var unused = (int)((packed.RowBytes * PngHeader.ByteBits) - (TwoPixels.Width * mode.Channels * depth));
        wire[^1] &= (byte)(byte.MaxValue << unused);
        await Assert.That(native.AsSpan().SequenceEqual(wire.AsSpan(1))).IsTrue();
        if (depth == PngHeader.WideDepth)
        {
            return;
        }

        const int ByteScale = 0x101;
        var pixels = new ushort[TwoPixels.RedGreenBlueAlphaSampleCount];
        await Assert.That(PngDecoder.DecodeRedGreenBlueAlpha16(encoded, pixels, cancellationToken)).IsEqualTo(TwoPixels);
        await Assert.That(pixels.AsSpan().SequenceEqual(redGreenBlueAlpha.Select(static value => (ushort)(value * ByteScale)).ToArray())).IsTrue();
    }

    /// <summary>Checks that a palette index cannot refer past the last supplied colour.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_UndefinedPaletteIndex_RejectsImage(CancellationToken cancellationToken)
    {
        await using var source = OpenPng(new(TwoPixels, PngHeader.ByteBits, PngHeader.Indexed, Interlaced: false));
        WriteChunk(source, PngChunk.Palette, [0x11, 0x22, 0x33]);
        WriteChunk(source, PngChunk.ImageData, Compress([0, 0, 1]));
        await AssertInvalidImageAsync(source, cancellationToken);
        var encoded = source.GetBuffer().AsMemory(0, (int)source.Length);
        var output = new byte[TwoPixels.Width];
        await Assert.That(() => PngDecoder.OpenPacked(encoded, cancellationToken).Decode(output, cancellationToken)).Throws<InvalidDataException>();
        var raster = new byte[TwoPixels.Width * PackedRedGreenBlueSamples.PixelBytes];
        await Assert.That(() => PngDecoder.OpenPacked(encoded, cancellationToken).DecodeRaster(raster, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Looks up full-byte indices even when the palette has only two entries.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The output layout and pixel assertions.</returns>
    [Test]
    public async Task DecodeRaster_OpaqueEightBitPalette_WritesRedGreenBlue(CancellationToken cancellationToken)
    {
        await using var source = OpenPng(new(TwoPixels, PngHeader.ByteBits, PngHeader.Indexed, Interlaced: false));
        WriteChunk(source, PngChunk.Palette, [0x11, 0x22, 0x33, 0xAA, 0xBB, 0xCC]);
        WriteChunk(source, PngChunk.ImageData, Compress([0, 1, 0]));
        WriteChunk(source, PngChunk.End, []);
        var image = PngDecoder.OpenPacked(source.GetBuffer().AsMemory(0, (int)source.Length), cancellationToken);
        var raster = new byte[image.RasterByteCount];
        image.DecodeRaster(raster, cancellationToken);

        await Assert.That(image.RasterFormat).IsEqualTo(PngRasterFormat.RedGreenBlue24);
        await Assert.That(raster.AsSpan().SequenceEqual<byte>([0xAA, 0xBB, 0xCC, 0x11, 0x22, 0x33])).IsTrue();
    }

    /// <summary>Opens an oversized wire layout without sizing or inflating an impossible output buffer.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PackedRowLargerThanSpan_RejectsDestination(CancellationToken cancellationToken)
    {
        await using var source = OpenPng(new(new(int.MaxValue, 1), PngHeader.WideDepth, PngHeader.RedGreenBlue, Interlaced: false));
        WriteChunk(source, PngChunk.ImageData, []);
        WriteChunk(source, PngChunk.End, []);
        var encoded = source.GetBuffer().AsMemory(0, (int)source.Length);
        await Assert.That(() => PngDecoder.OpenPacked(encoded, cancellationToken).ByteCount).Throws<InvalidDataException>();
        await Assert.That(() => PngDecoder.OpenPacked(encoded, cancellationToken).Decode([], cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that transparency uses the full sample and not its rounded eight-bit value.</summary>
    /// <param name="color">The original colour type.</param>
    /// <param name="row">The two scanline samples, in hexadecimal.</param>
    /// <param name="key">The original transparency key, in hexadecimal.</param>
    /// <param name="expected">The expected RGBA8 bytes, in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PngHeader.Gray, "0044444445", "4444", "44444400444444FF")]
    [Arguments(PngHeader.RedGreenBlue, "00111122223333111122223334", "111122223333", "11223300112233FF")]
    public async Task Decode_SixteenBitColorKey_MatchesBeforeScaling(int color, string row, string key, string expected, CancellationToken cancellationToken)
    {
        await using var source = OpenPng(new(TwoPixels, PngHeader.WideDepth, color, Interlaced: false));
        WriteChunk(source, PngChunk.Transparency, Convert.FromHexString(key));
        WriteChunk(source, PngChunk.ImageData, Compress(Convert.FromHexString(row)));
        await AssertImageAsync(source, TwoPixels, Convert.FromHexString(expected), cancellationToken);
        var packed = PngDecoder.OpenPacked(source.GetBuffer().AsMemory(0, (int)source.Length), cancellationToken);
        await Assert.That(packed.Transparency.SequenceEqual(Convert.FromHexString(key))).IsTrue();
    }

    /// <summary>Checks exact grayscale and RGB key comparisons across both bytes of each sample.</summary>
    /// <param name="color">The PNG colour type.</param>
    /// <param name="row">The reconstructed scanline in hexadecimal, including the filter byte.</param>
    /// <param name="key">The colour key in hexadecimal.</param>
    /// <param name="expected">The expected native words written as big-endian hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PngHeader.Gray, "0044444445", "4444", "4444444444440000444544454445FFFF")]
    [Arguments(PngHeader.RedGreenBlue, "00111122223333111122223334", "111122223333", "1111222233330000111122223334FFFF")]
    public async Task DecodeRedGreenBlueAlpha16_OriginalPrecisionKey_DoesNotHideNeighbouringSamples(int color, string row, string key, string expected, CancellationToken cancellationToken)
    {
        await using var file = OpenPng(new(TwoPixels, PngHeader.WideDepth, color, Interlaced: false));
        WriteChunk(file, PngChunk.Transparency, Convert.FromHexString(key));
        var payload = Compress(Convert.FromHexString(row));
        foreach (var value in payload)
        {
            WriteChunk(file, PngChunk.ImageData, []);
            WriteChunk(file, PngChunk.ImageData, [value]);
        }

        WriteChunk(file, PngChunk.ImageData, []);
        WriteChunk(file, PngChunk.End, []);
        var pixels = new ushort[TwoPixels.RedGreenBlueAlphaSampleCount];
        await Assert.That(PngDecoder.DecodeRedGreenBlueAlpha16(file.GetBuffer().AsMemory(0, (int)file.Length), pixels, cancellationToken)).IsEqualTo(TwoPixels);
        var words = Convert.FromHexString(expected);
        for (var index = 0; index < pixels.Length; index++)
        {
            await Assert.That(pixels[index]).IsEqualTo(BinaryPrimitives.ReadUInt16BigEndian(words.AsSpan(index * sizeof(ushort))));
        }
    }

    /// <summary>Matches colour keys before expanding packed samples or discarding low sample bytes.</summary>
    /// <param name="depth">The source sample depth.</param>
    /// <param name="color">The PNG colour type.</param>
    /// <param name="row">The filtered row as hexadecimal.</param>
    /// <param name="key">The original transparency key as hexadecimal.</param>
    /// <param name="expected">The expected straight BGRA bytes as hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The output layout and pixel assertions.</returns>
    [Test]
    [Arguments(2, PngHeader.Gray, "0060", "0001", "55555500AAAAAAFF")]
    [Arguments(PngHeader.ByteBits, PngHeader.Gray, "001213", "0012", "12121200131313FF")]
    [Arguments(PngHeader.WideDepth, PngHeader.Gray, "0012FF12FE", "12FF", "12121200121212FF")]
    [Arguments(PngHeader.WideDepth, PngHeader.RedGreenBlue, "0012FF34FF56FF12FF34FF56FE", "12FF34FF56FF", "56341200563412FF")]
    public async Task DecodeRaster_ColorKey_MatchesAtOriginalPrecision(int depth, int color, string row, string key, string expected, CancellationToken cancellationToken)
    {
        await using var file = OpenPng(new(TwoPixels, depth, color, Interlaced: false));
        WriteChunk(file, PngChunk.Transparency, Convert.FromHexString(key));
        WriteChunk(file, PngChunk.ImageData, Compress(Convert.FromHexString(row)));
        WriteChunk(file, PngChunk.End, []);
        var image = PngDecoder.OpenPacked(file.GetBuffer().AsMemory(0, (int)file.Length), cancellationToken);
        var output = new byte[image.RasterByteCount];
        image.DecodeRaster(output, cancellationToken);

        await Assert.That(image.RasterFormat).IsEqualTo(PngRasterFormat.BlueGreenRedAlpha32);
        await Assert.That(output.AsSpan().SequenceEqual(Convert.FromHexString(expected))).IsTrue();
    }

    /// <summary>Checks that a valid PNG chunk CRC does not hide a missing or corrupt zlib trailer.</summary>
    /// <param name="truncate">Whether to remove the final trailer byte instead of changing it.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeRedGreenBlueAlpha16_DamagedZlibTrailer_RejectsImage(bool truncate, CancellationToken cancellationToken)
    {
        await using var file = OpenPng(new(TwoPixels, PngHeader.WideDepth, PngHeader.Gray, Interlaced: false));
        var payload = Compress([0x00, 0x12, 0x34, 0xAB, 0xCD]);
        payload[^1] ^= 1;
        WriteChunk(file, PngChunk.ImageData, payload.AsSpan(0, payload.Length - (truncate ? 1 : 0)));
        WriteChunk(file, PngChunk.End, []);
        var pixels = new ushort[TwoPixels.RedGreenBlueAlphaSampleCount];
        var encoded = file.GetBuffer().AsMemory(0, (int)file.Length);
        await Assert.That(() => PngDecoder.DecodeRedGreenBlueAlpha16(encoded, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks all five byte predictors, including modulo addition and the floor of an odd average.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FilterTypes_ReconstructsScanlines(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 5;
        var size = new ImageSize(Width, Height);
        await using var source = OpenPng(new(size, PngHeader.ByteBits, PngHeader.Gray, Interlaced: false));
        WriteChunk(source, PngChunk.ImageData, Compress([0x00, 0xFA, 0x04, 0x10, 0x01, 0x02, 0xFF, 0xDB, 0x02, 0xFE, 0x00, 0x38, 0x03, 0x14, 0xF0, 0x24, 0x04, 0xB4, 0x2A, 0x88]));
        await AssertImageAsync(source, size, GrayPixels([0xFA, 0x04, 0x10, 0x02, 0x01, 0xDC, 0x00, 0x01, 0x14, 0x14, 0xFA, 0xAB, 0xC8, 0x24, 0xAC]), cancellationToken);
    }

    /// <summary>Checks that short Adam7 passes consume no rows and that filter history starts fresh in each pass.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Adam7WithEmptyPasses_MapsPixelsAndResetsFilter(CancellationToken cancellationToken)
    {
        const int Dimension = 3;
        var size = new ImageSize(Dimension, Dimension);
        await using var source = OpenPng(new(size, PngHeader.ByteBits, PngHeader.Gray, Interlaced: true));
        WriteChunk(source, PngChunk.ImageData, Compress([0x02, 0x11, 0x02, 0x33, 0x02, 0x77, 0x99, 0x02, 0x22, 0x02, 0x66, 0x02, 0x44, 0x55, 0x66]));
        await AssertImageAsync(source, size, GrayPixels([0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88, 0x99]), cancellationToken);
    }

    /// <summary>Checks a zlib header, DEFLATE blocks and Adler-32 trailer spread over separate one-byte IDAT chunks.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OneByteAndEmptyIdatChunks_ReadsOneZlibStream(CancellationToken cancellationToken)
    {
        await using var source = OpenPng(new(TwoPixels, PngHeader.ByteBits, PngHeader.Gray, Interlaced: false));
        foreach (var value in Compress([0x00, 0x16, 0x60]))
        {
            WriteChunk(source, PngChunk.ImageData, []);
            WriteChunk(source, PngChunk.ImageData, [value]);
        }

        WriteChunk(source, PngChunk.ImageData, []);
        await AssertImageAsync(source, TwoPixels, GrayPixels([0x16, 0x60]), cancellationToken);

        const int SourceOffset = 5;
        const int StackBytes = 512;
        Span<byte> storage = stackalloc byte[StackBytes];
        var borrowed = storage.Slice(SourceOffset, (int)source.Length);
        source.GetBuffer().AsSpan(0, borrowed.Length).CopyTo(borrowed);
        var image = PngDecoder.OpenPackedSpan(borrowed, cancellationToken);
        Span<byte> raster = stackalloc byte[sizeof(ushort)];
        image.DecodeRaster(raster, cancellationToken);
        await Assert.That(raster.SequenceEqual<byte>([0x16, 0x60])).IsTrue();
    }

    /// <summary>Checks that the grayscale SIMD loop and scalar fallback write identical RGBA with a tail.</summary>
    /// <param name="vectorize">Whether to select the vector loop.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExpandGray_PartialVector_MatchesRedGreenBlueAlpha(bool vectorize)
    {
        ReadOnlySpan<byte> gray = [0x00, 0xFF, 0x81, 0x1A, 0x05];
        var pixels = new byte[gray.Length * ImageSize.PixelBytes];
        PngPixelFormat.ExpandGray(gray, pixels, vectorize);
        await Assert.That(pixels.AsSpan().SequenceEqual(GrayPixels(gray))).IsTrue();
    }

    /// <summary>Checks that future ancillary chunk types are skipped even with the reserved case bit set.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnknownAncillaryReservedBit_SkipsChunk(CancellationToken cancellationToken)
    {
        const uint ReservedAncillary = 0x76706167;
        await using var source = OpenPng(new(TwoPixels, PngHeader.ByteBits, PngHeader.Gray, Interlaced: false));
        WriteChunk(source, ReservedAncillary, []);
        WriteChunk(source, PngChunk.ImageData, Compress([0x00, 0x16, 0x60]));
        await AssertImageAsync(source, TwoPixels, GrayPixels([0x16, 0x60]), cancellationToken);
    }

    /// <summary>Checks that malformed names and unknown critical chunks cannot be skipped.</summary>
    /// <param name="type">The four chunk type bytes as a big-endian integer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x56704167U)] // VpAg: critical and unknown.
    [Arguments(0x76314167U)] // v1Ag: digits are not allowed in chunk names.
    public async Task Decode_InvalidOrUnknownCriticalChunk_RejectsImage(uint type, CancellationToken cancellationToken)
    {
        await using var source = OpenPng(new(TwoPixels, PngHeader.ByteBits, PngHeader.Gray, Interlaced: false));
        WriteChunk(source, type, []);
        WriteChunk(source, PngChunk.ImageData, Compress([0x00, 0x16, 0x60]));
        await AssertInvalidImageAsync(source, cancellationToken);
    }

    /// <summary>Checks that the inflated scanline has the exact declared byte count.</summary>
    /// <param name="bytes">The malformed uncompressed scanline, in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0016")]
    [Arguments("00166000")]
    public async Task Decode_UnexpectedInflatedSize_RejectsImage(string bytes, CancellationToken cancellationToken)
    {
        await using var source = OpenPng(new(TwoPixels, PngHeader.ByteBits, PngHeader.Gray, Interlaced: false));
        WriteChunk(source, PngChunk.ImageData, Compress(Convert.FromHexString(bytes)));
        await AssertInvalidImageAsync(source, cancellationToken);
    }

    /// <summary>Fuzzes lengths, names, payloads and CRCs in a small PNG while keeping its signature intact.</summary>
    /// <param name="cancellationToken">Cancels the mutation loop.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(FuzzTimeoutMilliseconds)]
    public async Task Decode_BoundedChunkMutations_RejectsDamage(CancellationToken cancellationToken)
    {
        const int Seed = 231_773;
        var random = new SeededRandom(Seed);
        await using var source = OpenPng(new(TwoPixels, PngHeader.ByteBits, PngHeader.Gray, Interlaced: false));
        WriteChunk(source, PngChunk.ImageData, Compress([0x00, 0x16, 0x60]));
        WriteChunk(source, PngChunk.End, []);
        var valid = source.ToArray();
        var damaged = new byte[valid.Length];
        var pixels = new byte[TwoPixels.RedGreenBlueAlphaByteCount];
        for (var sample = 0; sample < FuzzSamples; sample++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            valid.CopyTo(damaged, 0);
            var offset = random.Next(sizeof(ulong), damaged.Length);
            damaged[offset] ^= (byte)(1 << random.Next(PngHeader.ByteBits));
            await Assert.That(() => ImageDecoders.Decode(damaged, pixels, cancellationToken)).Throws<InvalidDataException>();

            var length = random.Next(sizeof(ulong), damaged.Length);
            await Assert.That(() => ImageDecoders.Decode(valid.AsMemory(0, length), pixels, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Fuzzes invalid filter bytes in valid zlib and PNG chunk framing.</summary>
    /// <param name="cancellationToken">Cancels the mutation loop.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(FuzzTimeoutMilliseconds)]
    public async Task Decode_BoundedFilterMutations_RejectsUnknownFilters(CancellationToken cancellationToken)
    {
        const int Seed = 539_711;
        const int FilterCount = 5;
        var random = new SeededRandom(Seed);
        var row = new byte[TwoPixels.Width + 1];
        for (var sample = 0; sample < FuzzSamples; sample++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            random.NextBytes(row);
            row[0] = (byte)random.Next(FilterCount, byte.MaxValue + 1);
            await using var source = OpenPng(new(TwoPixels, PngHeader.ByteBits, PngHeader.Gray, Interlaced: false));
            WriteChunk(source, PngChunk.ImageData, Compress(row));
            await AssertInvalidImageAsync(source, cancellationToken);
        }
    }

    /// <summary>Begins a PNG with the chosen dimensions and sample format.</summary>
    /// <param name="mode">The values for IHDR.</param>
    /// <returns>The stream ready for further chunks.</returns>
    private static MemoryStream OpenPng(PngHeader mode)
    {
        const int HeaderLength = 13;
        const int Depth = 8;
        const int Color = 9;
        const int Interlace = 12;
        Span<byte> header = stackalloc byte[HeaderLength];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, mode.Size.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[sizeof(int)..], mode.Size.Height);
        header[Depth] = (byte)mode.Depth;
        header[Color] = (byte)mode.Color;
        header[Interlace] = (byte)(mode.Interlaced ? 1 : 0);
        var source = new MemoryStream();
        source.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(source, PngChunk.Header, header);
        return source;
    }

    /// <summary>Appends a chunk with its length and checksum.</summary>
    /// <param name="source">The PNG being assembled.</param>
    /// <param name="type">The chunk type as a big-endian integer.</param>
    /// <param name="data">The chunk payload.</param>
    private static void WriteChunk(MemoryStream source, uint type, ReadOnlySpan<byte> data)
    {
        Span<byte> framing = stackalloc byte[PngChunk.DataOffset];
        BinaryPrimitives.WriteInt32BigEndian(framing, data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(framing[sizeof(uint)..], type);
        var start = (int)source.Position + sizeof(uint);
        source.Write(framing);
        source.Write(data);
        var cyclicRedundancyCheck = CyclicRedundancyCheck32.Compute(source.GetBuffer().AsSpan(start, sizeof(uint) + data.Length), CancellationToken.None);
        BinaryPrimitives.WriteUInt32BigEndian(framing, cyclicRedundancyCheck);
        source.Write(framing[..sizeof(uint)]);
    }

    /// <summary>Compresses the specified raw filtered scanlines without a PNG encoder.</summary>
    /// <param name="scanlines">The uncompressed data including filter bytes.</param>
    /// <returns>The zlib data.</returns>
    private static byte[] Compress(ReadOnlySpan<byte> scanlines)
    {
        using var payload = new MemoryStream();
        using (var zlib = new ZLibStream(payload, CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.Write(scanlines);
        }

        return payload.ToArray();
    }

    /// <summary>Converts independent grayscale expectations to opaque RGBA.</summary>
    /// <param name="samples">The expected eight-bit samples in output order.</param>
    /// <returns>The expected pixels.</returns>
    private static byte[] GrayPixels(ReadOnlySpan<byte> samples)
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        var pixels = new byte[samples.Length * ImageSize.PixelBytes];
        for (var index = 0; index < samples.Length; index++)
        {
            var pixel = pixels.AsSpan(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            pixel[..Alpha].Fill(samples[index]);
            pixel[Alpha] = byte.MaxValue;
        }

        return pixels;
    }

    /// <summary>Terminates the PNG and verifies dimensions and exact RGBA bytes at the public entry point.</summary>
    /// <param name="source">The PNG up to the end marker.</param>
    /// <param name="size">The expected dimensions.</param>
    /// <param name="expected">The expected pixels in order.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    private static async Task AssertImageAsync(MemoryStream source, ImageSize size, byte[] expected, CancellationToken cancellationToken)
    {
        WriteChunk(source, PngChunk.End, []);
        var encoded = source.GetBuffer().AsMemory(0, (int)source.Length);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.GetSize(encoded.Span, cancellationToken)).IsEqualTo(size);
        await Assert.That(ImageDecoders.Decode(encoded, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Ends a malformed PNG and verifies that the public decoder reports invalid data.</summary>
    /// <param name="source">The PNG up to the end marker.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    private static async Task AssertInvalidImageAsync(MemoryStream source, CancellationToken cancellationToken)
    {
        WriteChunk(source, PngChunk.End, []);
        var encoded = source.GetBuffer().AsMemory(0, (int)source.Length);
        var pixels = new byte[TwoPixels.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(encoded, pixels, cancellationToken)).Throws<InvalidDataException>();
    }
}
