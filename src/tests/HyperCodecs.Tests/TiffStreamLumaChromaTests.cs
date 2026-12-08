// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks Section 21 TIFF decoding through the asynchronous seekable API.</summary>
public sealed class TiffStreamLumaChromaTests
{
    /// <summary>The neutral studio and full-range chroma code.</summary>
    private const byte Neutral = 128;

    /// <summary>A tile edge that is also divisible by every legal sampling factor.</summary>
    private const int TileSide = 16;

    /// <summary>Restores byte order before undoing prediction on full-resolution chunky codes.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The two known pixels.</returns>
    [Test]
    public async Task DecodeAsync_LeastSignificantBitFirstAndPredictor_RestoresCodes(CancellationToken cancellationToken)
    {
        const int Width = 2;
        var size = new ImageSize(Width, 1);
        var layout = new TiffLumaChromaFixture(size, new(1, 1), 1, false, false, 1, false) { Reversed = true, Predictor = true };
        var file = TiffLumaChromaFixture.Create(layout, [Convert.FromHexString("1401013C0000")], false);
        await using var stream = new MemoryStream(file, writable: false);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(await TiffStreams.DecodeAsync(stream, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("282828FF646464FF");
    }

    /// <summary>Applies the studio-range reference codes to separate Deflate planes.</summary>
    /// <param name="cancellationToken">Cancels the seekable read.</param>
    /// <returns>The color and output guard assertions.</returns>
    [Test]
    public async Task DecodeAsync_PlanarDeflateWithShortReads_ExpandsReferenceCodes(CancellationToken cancellationToken)
    {
        const int Side = 2;
        const int PrefixBytes = 11;
        const byte Black = 16;
        const byte White = 235;
        var size = new ImageSize(Side, Side);
        var image = TiffLumaChromaFixture.Create(new(size, size, Side, false, true, 1, true), [[Black, White, White, Black], [Neutral], [Neutral]], true);
        var file = new byte[PrefixBytes + image.Length];
        image.CopyTo(file.AsSpan(PrefixBytes));
        await using var stream = new ShortReads(file) { Position = PrefixBytes };
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        await Assert.That(await TiffStreams.DecodeAsync(stream, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("000000FFFFFFFFFFFFFFFFFF000000FF00");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Reads two rows of padded tiles and interpolates colored chroma across their boundaries.</summary>
    /// <param name="planar">Whether each component has a separate tile grid.</param>
    /// <param name="deflate">Whether to encode the tile samples with zlib.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The visible-pixel check.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task DecodeAsync_PaddedTiles_MatchesMemoryReconstruction(bool planar, bool deflate, CancellationToken cancellationToken)
    {
        const int Sampling = 2;
        const int TileCount = 4;
        const int Channels = 3;
        const int Seed = 817;
        var size = new ImageSize(TileSide + 1, TileSide + 1);
        var factors = new ImageSize(Sampling, Sampling);
        var lengths = planar
            ? new[] { TileSide * TileSide, TileSide * TileSide / TileCount, TileSide * TileSide / TileCount }
            : [(TileSide * TileSide / TileCount) * (TileCount + Sampling)];
        var segments = new byte[TileCount * (planar ? Channels : 1)][];
        var random = new SeededRandom(Seed);
        for (var index = 0; index < segments.Length; index++)
        {
            var segment = new byte[lengths[index / TileCount]];
            random.NextBytes(segment);
            segments[index] = segment;
        }

        var file = TiffLumaChromaFixture.Create(new(size, factors, TileSide, true, planar, 1, deflate), segments, false);
        await using var stream = new MemoryStream(file, writable: false);
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = new byte[expected.Length];
        _ = ImageDecoders.Decode(file, expected, cancellationToken);
        await Assert.That(await TiffStreams.DecodeAsync(stream, actual, cancellationToken)).IsEqualTo(size);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects both an invalid positioning and a truncated separate-plane table.</summary>
    /// <param name="positioning">The file's positioning value.</param>
    /// <param name="planeCount">The number of stored planes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The decoding failure check.</returns>
    [Test]
    [Arguments(3U, 3)]
    [Arguments(1U, 2)]
    public async Task DecodeAsync_InvalidMetadata_RejectsPage(uint positioning, int planeCount, CancellationToken cancellationToken)
    {
        const int Side = 2;
        var size = new ImageSize(Side, Side);
        var segments = new byte[planeCount][];
        Array.Fill(segments, new byte[1]);
        segments[0] = new byte[Side * Side];
        var file = TiffLumaChromaFixture.Create(new(size, size, Side, false, true, positioning, false), segments, false);
        await using var stream = new MemoryStream(file, writable: false);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(async () => await TiffStreams.DecodeAsync(stream, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Validates field lengths and tile geometry before unpacking a segment.</summary>
    /// <param name="tag">The directory field to replace.</param>
    /// <param name="count">The malformed field's value count.</param>
    /// <param name="value">The malformed field's inline value.</param>
    /// <param name="deflate">Whether the segment is compressed.</param>
    /// <param name="tiled">Whether the directory has tile fields.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The invalid metadata check.</returns>
    [Test]
    [Arguments((ushort)TiffTag.RowsPerStrip, 2U, 0U, false, false)]
    [Arguments((ushort)TiffTag.BitsPerSample, 2U, 0U, false, false)]
    [Arguments((ushort)TiffTag.LumaChromaSubsampling, 1U, 1U, false, false)]
    [Arguments((ushort)TiffTag.TileWidth, 1U, 15U, false, true)]
    [Arguments((ushort)TiffTag.StripByteCounts, 1U, 1U, false, false)]
    [Arguments((ushort)TiffTag.StripByteCounts, 1U, 0U, true, false)]
    public async Task DecodeAsync_MalformedField_ThrowsInvalidData(ushort tag, uint count, uint value, bool deflate, bool tiled, CancellationToken cancellationToken)
    {
        const int Sampling = 2;
        const int SamplingBytes = 6;
        var size = new ImageSize(Sampling, Sampling);
        var file = TiffLumaChromaFixture.Create(new(size, size, tiled ? TileSide : Sampling, tiled, false, 1, deflate), [new byte[SamplingBytes]], false);
        var entry = FindEntry(file, tag);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[sizeof(uint)..], count);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[sizeof(ulong)..], value);
        await using var stream = new MemoryStream(file, writable: false);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(async () => await TiffStreams.DecodeAsync(stream, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a directory that overlaps its own header without closing the caller's stream.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The malformed header check.</returns>
    [Test]
    public async Task GetSizeAsync_OverlappingDirectory_LeavesStreamOpen(CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream("II*\0\u0001\0\0\0"u8.ToArray(), writable: false);
        await Assert.That(async () => await TiffStreams.GetSizeAsync(stream, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects incorrect component counts and explicit non-eight-bit codes.</summary>
    /// <param name="invalidDepth">Whether the unsupported value is the sample width rather than the component count.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The unsupported layout check.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeAsync_UnsupportedSamples_ThrowsNotSupported(bool invalidDepth, CancellationToken cancellationToken)
    {
        const int Side = 2;
        const int InvalidChannelCount = 4;
        var size = new ImageSize(Side, Side);
        var file = TiffLumaChromaFixture.Create(new(size, size, Side, false, false, 1, false), [Convert.FromHexString("010203048080")], false);
        if (invalidDepth)
        {
            var entry = FindEntry(file, (ushort)TiffTag.BitsPerSample);
            var valueOffset = BinaryPrimitives.ReadUInt32LittleEndian(entry[sizeof(ulong)..]);
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan((int)valueOffset), 1);
        }
        else
        {
            var entry = FindEntry(file, (ushort)TiffTag.SamplesPerPixel);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[sizeof(ulong)..], InvalidChannelCount);
        }

        await using var stream = new MemoryStream(file, writable: false);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(async () => await TiffStreams.DecodeAsync(stream, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks generated valid strips and truncations against exact bytes and output bounds.</summary>
    /// <param name="cancellationToken">Cancels generated decodes.</param>
    /// <returns>The CsCheck property run.</returns>
    [Test]
    public async Task DecodeAsync_GeneratedStripsAndTruncations_KeepWritesWithinPage(CancellationToken cancellationToken)
    {
        const int MaximumSide = 32;
        const int Cases = 200;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], static (width, height) => new ImageSize(width, height));
        await Gen.Select(sizes, Gen.Byte, Gen.Bool, static (size, value, truncate) => new StreamCase(size, value, truncate))
            .SampleAsync(sample => VerifyGeneratedAsync(sample, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks one independent constant raster, or its truncated encoding.</summary>
    /// <param name="sample">The generated geometry, luma and truncation flag.</param>
    /// <param name="cancellationToken">Cancels the seekable read.</param>
    /// <returns>The sample's assertions.</returns>
    private static async Task VerifyGeneratedAsync(StreamCase sample, CancellationToken cancellationToken)
    {
        const int Sampling = 2;
        const int SamplesPerUnit = 6;
        var (size, value, truncate) = sample;
        var units = ((size.Width + 1) / Sampling) * ((size.Height + 1) / Sampling);
        var chromas = new byte[units * SamplesPerUnit];
        chromas.AsSpan().Fill(Neutral);
        for (var offset = 0; offset < chromas.Length; offset += SamplesPerUnit)
        {
            chromas.AsSpan(offset, SamplesPerUnit - Sampling).Fill(value);
        }

        var file = TiffLumaChromaFixture.Create(new(size, new(Sampling, Sampling), size.Height, false, false, 1, false), [chromas], false);
        await using var stream = new MemoryStream(file, 0, file.Length - (truncate ? 1 : 0), writable: false);
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        if (truncate)
        {
            await Assert.That(async () => await TiffStreams.DecodeAsync(stream, output, cancellationToken)).Throws<InvalidDataException>();
        }
        else
        {
            await Assert.That(await TiffStreams.DecodeAsync(stream, output, cancellationToken)).IsEqualTo(size);
            var pixel = new[] { value, value, value, byte.MaxValue };
            await Assert.That(AllMatch(output.AsSpan(0, size.RedGreenBlueAlphaByteCount), pixel)).IsTrue();
        }

        await Assert.That(output[^1]).IsEqualTo((byte)0);
    }

    /// <summary>Compares every packed pixel to one independently expected color.</summary>
    /// <param name="pixels">The decoded page.</param>
    /// <param name="pixel">One reference pixel.</param>
    /// <returns>Whether every pixel matches the reference.</returns>
    private static bool AllMatch(ReadOnlySpan<byte> pixels, ReadOnlySpan<byte> pixel)
    {
        while (!pixels.IsEmpty)
        {
            if (!pixels[..ImageSize.PixelBytes].SequenceEqual(pixel))
            {
                return false;
            }

            pixels = pixels[ImageSize.PixelBytes..];
        }

        return true;
    }

    /// <summary>Locates a field in a classic little-endian test directory.</summary>
    /// <param name="file">The generated image.</param>
    /// <param name="tag">The entry to edit.</param>
    /// <returns>The encoded field slot.</returns>
    /// <exception cref="InvalidOperationException">The generated fixture lacks the field.</exception>
    private static Span<byte> FindEntry(Span<byte> file, ushort tag)
    {
        const int FirstEntry = sizeof(ulong) + sizeof(ushort);
        var fields = BinaryPrimitives.ReadUInt16LittleEndian(file[sizeof(ulong)..]);
        for (var index = 0; index < fields; index++)
        {
            var entry = file.Slice(FirstEntry + (index * ClassicTiffFields.EntryBytes), ClassicTiffFields.EntryBytes);
            if (BinaryPrimitives.ReadUInt16LittleEndian(entry) == tag)
            {
                return entry;
            }
        }

        throw new InvalidOperationException("The requested test fixture field is absent.");
    }

    /// <summary>Generated input for a single neutral strip.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="Luma">The repeated luma code.</param>
    /// <param name="Truncate">Whether to remove the last sample byte.</param>
    private readonly record struct StreamCase(ImageSize Size, byte Luma, bool Truncate);

    /// <summary>Forces actual suspension and partial reads for fields and compressed pixels.</summary>
    /// <param name="data">The complete stream, including any prefix.</param>
    private sealed class ShortReads(byte[] data) : MemoryStream(data, writable: false)
    {
        /// <summary>The cap on bytes returned by a single read.</summary>
        private const int MaximumRead = 7;

        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            return await base.ReadAsync(buffer[..Math.Min(buffer.Length, MaximumRead)], cancellationToken).ConfigureAwait(false);
        }
    }
}
