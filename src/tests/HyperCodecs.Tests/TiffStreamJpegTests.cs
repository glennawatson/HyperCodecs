// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks bounded, asynchronous reading of JPEG-in-TIFF strips and table data.</summary>
public sealed class TiffStreamJpegTests
{
    /// <summary>Checks that file-relative seeks work for an embedded TIFF with an odd final strip.</summary>
    /// <param name="cancellationToken">Cancels encoding and reading.</param>
    /// <returns>The decode assertions.</returns>
    [Test]
    public async Task DecodeAsync_EmbeddedSubsampledStrips_MatchesMemoryDecoder(CancellationToken cancellationToken)
    {
        const int Prefix = 31;
        const int Quality = 90;
        const int Width = 513;
        const int Height = 257;
        const int Seed = 71;
        const byte Tail = 47;
        var size = new ImageSize(Width, Height);
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(redGreenBlueAlpha);
        var encoded = new ArrayBufferWriter<byte>();
        encoded.GetSpan(Prefix)[..Prefix].Fill(Tail);
        encoded.Advance(Prefix);
        TiffImages.EncodeJpeg(redGreenBlueAlpha, size, encoded, Quality, JpegChromaSubsampling.Yuv420, cancellationToken);
        await using var stream = new MemoryStream(encoded.WrittenSpan.ToArray(), writable: false) { Position = Prefix };
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(TiffImages.Decode(encoded.WrittenMemory[Prefix..], 0, expected, cancellationToken)).IsEqualTo(size);
        var actual = new byte[expected.Length + 1];
        actual[^1] = Tail;

        await Assert.That(await TiffStreams.DecodeAsync(stream, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(actual.AsSpan(..^1).SequenceEqual(expected)).IsTrue();
        await Assert.That(actual[^1]).IsEqualTo(Tail);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks that a sparse BigTIFF strip above 4 GiB is read without scanning the gap.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded pixel checks.</returns>
    [Test]
    public async Task DecodeAsync_SparseBigTiffJpeg_UsesLongStripOffset(CancellationToken cancellationToken)
    {
        const int Side = 8;
        const uint Expected = 0x4080C0FF;
        var size = new ImageSize(Side, Side);
        var jpeg = TiffJpegFixtures.Jpeg(size, TiffRedGreenBlue8.Components, hasTables: true, neutral: false, redGreenBlueIdentifiers: false);
        await using var stream = new SparseBigTiffStream(jpeg, size);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(await TiffStreams.DecodeAsync(stream, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(output)).IsEqualTo(Expected);
    }

    /// <summary>Rejects invalid directory values before decoding the first JPEG frame.</summary>
    /// <param name="tag">The tag whose inline count or value should change.</param>
    /// <param name="value">The invalid value.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The rejection and output assertions.</returns>
    [Test]
    [Arguments((ushort)TiffTag.TileHeight, 1U)]
    [Arguments((ushort)TiffTag.TileWidth, 1U)]
    [Arguments((ushort)TiffTag.TileByteCounts, 0U)]
    [Arguments((ushort)TiffTag.JpegTables, 0U)]
    public async Task DecodeAsync_InvalidTileOrTables_RejectsBeforeWriting(ushort tag, uint value, CancellationToken cancellationToken)
    {
        const int Side = 16;
        const byte Blank = 0xB4;
        var size = new ImageSize(1, 1);
        var jpeg = TiffJpegFixtures.Jpeg(new(Side, Side), 1, hasTables: false, neutral: false, redGreenBlueIdentifiers: false);
        var file = TiffJpegFixtures.Wrap(size, Side, TiffPhotometric.BlackIsZero, true, [jpeg], TiffJpegFixtures.SharedTables());
        var offset = tag == (ushort)TiffTag.JpegTables ? sizeof(uint) : sizeof(ulong);
        BinaryPrimitives.WriteUInt32LittleEndian(FindEntry(file, tag)[offset..], value);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        Array.Fill(output, Blank);
        await using var stream = new MemoryStream(file, writable: false);
        await Assert.That(async () => await TiffStreams.DecodeAsync(stream, output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(output.AsSpan().IndexOfAnyExcept(Blank)).IsEqualTo(-1);
    }

    /// <summary>Checks that omitted subsampling selects the TIFF 2-by-2 default rather than full chroma.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pixel parity assertions.</returns>
    [Test]
    public async Task DecodeAsync_OmittedSubsampling_UsesDefaultGrid(CancellationToken cancellationToken)
    {
        const int Quality = 90;
        const int Side = 21;
        const ushort IgnoredTag = 528;
        var size = new ImageSize(Side, Side);
        var destination = new ArrayBufferWriter<byte>();
        var written = new byte[size.RedGreenBlueAlphaByteCount];
        TiffImages.EncodeJpeg(written, size, destination, Quality, JpegChromaSubsampling.Yuv420, cancellationToken);
        var file = destination.WrittenSpan.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(FindEntry(file, (ushort)TiffTag.LumaChromaSubsampling), IgnoredTag);
        var expected = new byte[written.Length];
        await Assert.That(TiffImages.Decode(file, 0, expected, cancellationToken)).IsEqualTo(size);
        await using var stream = new MemoryStream(file, writable: false);
        await Assert.That(await TiffStreams.DecodeAsync(stream, written, cancellationToken)).IsEqualTo(size);
        await Assert.That(written.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Requires the nonfinal JPEG strip height to be a whole number of coded units.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The alignment rejection assertion.</returns>
    [Test]
    public async Task DecodeAsync_NonFinalPartialCodingUnit_RejectsStrips(CancellationToken cancellationToken)
    {
        const int Width = 8;
        const int RowsPerStrip = 7;
        var frame = TiffJpegFixtures.Jpeg(new(Width, RowsPerStrip), 1, hasTables: true, neutral: false, redGreenBlueIdentifiers: false);
        var size = new ImageSize(Width, RowsPerStrip + RowsPerStrip);
        var file = TiffJpegFixtures.Wrap(size, RowsPerStrip, TiffPhotometric.BlackIsZero, false, [frame, frame], []);
        await using var stream = new MemoryStream(file, writable: false);
        await Assert.That(async () => await TiffStreams.DecodeAsync(stream, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects nondefault chroma positioning on a JPEG YCbCr page.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The metadata rejection assertion.</returns>
    [Test]
    public async Task DecodeAsync_NonCenteredJpeg_RejectsUnsupportedProfile(CancellationToken cancellationToken)
    {
        const int Quality = 90;
        const int Side = 16;
        const ushort Cosited = 2;
        var size = new ImageSize(Side, Side);
        var destination = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpeg(new byte[size.RedGreenBlueAlphaByteCount], size, destination, Quality, JpegChromaSubsampling.Yuv444, cancellationToken);
        var file = destination.WrittenSpan.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(FindEntry(file, (ushort)TiffTag.LumaChromaPositioning)[sizeof(ulong)..], Cosited);
        await using var stream = new MemoryStream(file, writable: false);
        await Assert.That(async () => await TiffStreams.DecodeAsync(stream, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that SOF3 preserves the original RGB and cannot be mixed with a baseline strip.</summary>
    /// <param name="mixed">Whether the second strip uses another process.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>The decode or rejection assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeAsync_LosslessStrips_RequiresOneProcess(bool mixed, CancellationToken cancellationToken)
    {
        const int Side = 8;
        const int Seed = 87;
        var strip = new ImageSize(Side, Side);
        var original = new byte[strip.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(original);
        for (var alpha = ImageSize.PixelBytes - 1; alpha < original.Length; alpha += ImageSize.PixelBytes)
        {
            original[alpha] = byte.MaxValue;
        }

        var encoded = new ArrayBufferWriter<byte>();
        JpegLosslessEncoder.Encode(original, strip, encoded, cancellationToken);
        var first = encoded.WrittenSpan.ToArray();
        var second = mixed ? TiffJpegFixtures.Jpeg(strip, TiffRedGreenBlue8.Components, hasTables: true, neutral: false, redGreenBlueIdentifiers: false) : first;
        var size = new ImageSize(Side, Side + Side);
        var file = TiffJpegFixtures.Wrap(size, Side, TiffPhotometric.RedGreenBlue, false, [first, second], []);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await using var stream = new MemoryStream(file, writable: false);
        if (mixed)
        {
            await Assert.That(async () => await TiffStreams.DecodeAsync(stream, output, cancellationToken)).Throws<InvalidDataException>();
            return;
        }

        await Assert.That(await TiffStreams.DecodeAsync(stream, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan(0, original.Length).SequenceEqual(original)).IsTrue();
        await Assert.That(output.AsSpan(original.Length).SequenceEqual(original)).IsTrue();
    }

    /// <summary>Mutates the sample order independently of the JPEG payload.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The rejection assertion for separate component planes.</returns>
    [Test]
    public async Task DecodeAsync_SeparatePlanes_RejectsUnsupportedProfile(CancellationToken cancellationToken)
    {
        const int Side = 16;
        const int Quality = 90;
        const ushort SeparatePlanes = 2;
        var size = new ImageSize(Side, Side);
        var destination = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpeg(new byte[size.RedGreenBlueAlphaByteCount], size, destination, Quality, JpegChromaSubsampling.Yuv444, cancellationToken);
        var file = destination.WrittenSpan.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(FindEntry(file, (ushort)TiffTag.PlanarConfiguration)[sizeof(ulong)..], SeparatePlanes);
        await using var stream = new MemoryStream(file, writable: false);
        await Assert.That(async () => await TiffStreams.DecodeAsync(stream, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Mutates the global tables, coded strip, and file ending, checking output bounds in all cases.</summary>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    /// <returns>The property check.</returns>
    [Test]
    public Task DecodeAsync_MutatedFile_DoesNotWriteBeyondPage(CancellationToken cancellationToken)
    {
        const int Side = 8;
        const int Cases = 144;
        var size = new ImageSize(Side, Side);
        var jpeg = TiffJpegFixtures.Jpeg(size, 1, hasTables: false, neutral: false, redGreenBlueIdentifiers: false);
        var tables = TiffJpegFixtures.SharedTables();
        return Gen.Select(Gen.Int[1, tables.Length], Gen.Int[1, jpeg.Length], Gen.Byte[1, byte.MaxValue], static (tables, strip, mask) => new Mutation(tables, strip, mask))
            .SampleAsync(mutation => VerifyMutationAsync(size, jpeg, tables, mutation, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Finds the classic little-endian fixture's tag entry for mutation.</summary>
    /// <param name="file">The encoded fixture.</param>
    /// <param name="tag">The target tag.</param>
    /// <returns>The target directory entry.</returns>
    /// <exception cref="InvalidDataException">The fixture does not contain the requested tag.</exception>
    private static Span<byte> FindEntry(Span<byte> file, ushort tag)
    {
        const int EntryBytes = 12;
        var entries = file[TiffDirectoryReader.ClassicHeaderSize..];
        var count = BinaryPrimitives.ReadUInt16LittleEndian(entries);
        entries = entries[sizeof(ushort)..];
        for (var index = 0; index < count; index++)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(entries) == tag)
            {
                return entries[..EntryBytes];
            }

            entries = entries[EntryBytes..];
        }

        throw new InvalidDataException("The expected fixture tag is missing.");
    }

    /// <summary>Tests both in-range and truncated compressed data against guarded output.</summary>
    /// <param name="size">The valid image dimensions.</param>
    /// <param name="jpeg">The unmodified abbreviated strip.</param>
    /// <param name="tables">The unmodified global tables.</param>
    /// <param name="mutation">The mutation indexes and mask.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether decoding or rejection leaves the guard intact.</returns>
    private static async Task<bool> VerifyMutationAsync(ImageSize size, byte[] jpeg, byte[] tables, Mutation mutation, CancellationToken cancellationToken)
    {
        const byte Guard = 0xA3;
        var shared = tables.AsSpan(0, mutation.TableBytes).ToArray();
        shared[^1] ^= mutation.Mask;
        var file = TiffJpegFixtures.Wrap(size, size.Height, TiffPhotometric.BlackIsZero, false, [jpeg], shared);
        var length = file.Length - (mutation.StripBytes & 1);
        file[^mutation.StripBytes] ^= mutation.Mask;
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = Guard;
        await using var stream = new MemoryStream(file, 0, length, writable: false);
        try
        {
            if (await TiffStreams.DecodeAsync(stream, output, cancellationToken).ConfigureAwait(false) != size)
            {
                return false;
            }
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            // Damaged framing can be rejected without writing outside the visible page.
        }

        return output[^1] == Guard;
    }

    /// <summary>Identifies the JPEG table and strip bytes to mutate.</summary>
    /// <param name="TableBytes">The retained table length carrying the modified ending.</param>
    /// <param name="StripBytes">The byte position measured from the end.</param>
    /// <param name="Mask">The bits to flip.</param>
    private readonly record struct Mutation(int TableBytes, int StripBytes, byte Mask);
}
