// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Tests packed packet headers in main and tile-part markers (T.800 A.7.4–5).</summary>
public sealed class Jpeg2000PackedHeaderTests
{
    /// <summary>Checks out-of-order marker indices, interleaved parts and data-free trailing packets with or without delimiters.</summary>
    /// <param name="placement">Where headers are packed.</param>
    /// <param name="marked">Whether packet delimiters are encoded.</param>
    /// <param name="token">Cancels generation and decode.</param>
    /// <returns>The exact planar and packed sample comparisons.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(0, true)]
    [Arguments(1, false)]
    [Arguments(1, true)]
    [Arguments(2, false)]
    [Arguments(2, true)]
    public async Task Decode_PackedHeaders_HandlesInterleavedParts(int placement, bool marked, CancellationToken token)
    {
        var sample = Jpeg2000PackedHeaderInput.Build((Jpeg2000PackedHeaderInput.Placement)placement, marked, token);
        var native = new int[sample.Expected.Length];
        var raster = new byte[Jpeg2000PackedHeaderInput.Size.RedGreenBlueAlphaByteCount];
        var planar = Jpeg2000Decoder.DecodePlanar(sample.Data, native, token);
        var packed = ImageDecoders.Decode(sample.Data, raster, token);
        await Assert.That(planar.Size).IsEqualTo(Jpeg2000PackedHeaderInput.Size);
        await Assert.That(packed).IsEqualTo(planar.Size);
        await Assert.That(native.AsSpan().SequenceEqual(sample.Expected)).IsTrue();
        await Assert.That(MatchesGray(sample.Expected, raster)).IsTrue();
    }

    /// <summary>Checks that the packed header index stays readable after transferring a pooled fragment buffer.</summary>
    /// <param name="token">Cancels generation and indexing.</param>
    /// <returns>The packet stream state assertions.</returns>
    [Test]
    public async Task Open_PacketHeadersOutgrowScratch_RetainsBothTileStreams(CancellationToken token)
    {
        var image = Jpeg2000PackedHeaderInput.Build(Jpeg2000PackedHeaderInput.Placement.Main, true, token);
        await Assert.That(HasPooledPacketHeaders(image.Data, token)).IsTrue();
    }

    /// <summary>Rejects duplicate packing indices and lengths that go past the bounded table.</summary>
    /// <param name="token">Cancels generation and decode.</param>
    /// <returns>The format error assertions.</returns>
    [Test]
    public async Task Decode_InvalidMainPacking_RejectsDuplicateIndicesAndRunLengths(CancellationToken token)
    {
        var sample = Jpeg2000PackedHeaderInput.Build(Jpeg2000PackedHeaderInput.Placement.Main, true, token);
        var duplicate = sample.Data.AsSpan().ToArray();
        duplicate[sample.Markers.First + sizeof(uint)] = 0;
        var samples = new int[sample.Expected.Length];
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(duplicate, samples, token)).Throws<InvalidDataException>();

        var runLength = sample.Markers.Second + sizeof(uint) + 1;
        var truncated = sample.Data.AsSpan().ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(truncated.AsSpan(runLength), uint.MaxValue);
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(truncated, samples, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a packed main run count different from the number of SOT markers.</summary>
    /// <param name="extraRun">Whether PPM has too many runs rather than too few.</param>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The format error assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_MainRunCountDiffersFromTilePartCount_RejectsImage(bool extraRun, CancellationToken token)
    {
        var reference = Jpeg2000PackedHeaderInput.Build(Jpeg2000PackedHeaderInput.Placement.Main, true, token);
        var source = Jpeg2000PackedHeaderInput.ChangeMainRunCount(reference, extraRun);
        var samples = new int[reference.Expected.Length];
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(source, samples, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects files that place headers in both PPM and PPT and PPT that arrives after its body.</summary>
    /// <param name="token">Cancels generation and decode.</param>
    /// <returns>The format error assertions.</returns>
    [Test]
    public async Task Decode_ConflictingHeaderPlacement_RejectsImage(CancellationToken token)
    {
        var main = Jpeg2000PackedHeaderInput.Build(Jpeg2000PackedHeaderInput.Placement.Main, true, token);
        var mixed = Jpeg2000PackedHeaderInput.ReplaceFirstTilePacking(main.Data, [0xFF, 0x61, 0x00, 0x04, 0x00, 0x80], token);
        var samples = new int[main.Expected.Length];
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(mixed, samples, token)).Throws<InvalidDataException>();

        var tile = Jpeg2000PackedHeaderInput.Build(Jpeg2000PackedHeaderInput.Placement.Tile, true, token);
        var late = Jpeg2000PackedHeaderInput.ReplaceFirstTilePacking(tile.Data, [], token);
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(late, samples, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects consuming a nonempty body before its SOP sequence number becomes current.</summary>
    /// <returns>The format error assertion.</returns>
    [Test]
    public async Task AdvancePacket_BodyPrecedesItsSop_RejectsPacket() => await Assert.That(ConsumeBeforeStartMarker).Throws<InvalidDataException>();

    /// <summary>Exercises truncations and malformed PPM marker lengths with CsCheck.</summary>
    /// <param name="token">Cancels generation and decode.</param>
    [Test]
    public void Decode_MutatedMainPacking_ReportsInvalidData(CancellationToken token)
    {
        const int Cases = 200;
        var sample = Jpeg2000PackedHeaderInput.Build(Jpeg2000PackedHeaderInput.Placement.Main, true, token);
        var samples = new int[sample.Expected.Length];
        Gen.Int[sample.MainLength + 1, sample.Data.Length - 1].Sample(
            length => IsRejected(sample.Data.AsSpan(0, length), samples, token),
            iter: Cases,
            threads: 1);
    }

    /// <summary>Opens both packed streams after indexing with no room for body header fragments on the stack.</summary>
    /// <param name="source">The interleaved two-tile codestream.</param>
    /// <param name="token">Cancels indexing.</param>
    /// <returns>Whether both packet streams expose their packed headers.</returns>
    private static bool HasPooledPacketHeaders(ReadOnlySpan<byte> source, CancellationToken token)
    {
        const int Tiles = 2;
        var layout = Jpeg2000Header.ReadSize(source);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, token);
        Span<Jpeg2000TilePartsEntry> entries = stackalloc Jpeg2000TilePartsEntry[Tiles];
        Span<Jpeg2000TilePartsLink> links = stackalloc Jpeg2000TilePartsLink[Tiles];
        Span<Jpeg2000PackedHeadersFragment> fragments = stackalloc Jpeg2000PackedHeadersFragment[Jpeg2000TileIndex.StackFragments];
        using var index = new Jpeg2000TileIndex(source, main, layout.Grid.Count, new(entries, links, fragments), token);
        var left = index.Open(0, out _);
        var right = index.Open(1, out _);
        scoped var leftSequence = new Jpeg2000PacketSequence(main.Coding.Markers);
        scoped var rightSequence = new Jpeg2000PacketSequence(main.Coding.Markers);
        var leftPacket = left.Open(ref leftSequence);
        var rightPacket = right.Open(ref rightSequence);
        return !leftPacket.Header.IsEmpty && !rightPacket.Header.IsEmpty;
    }

    /// <summary>Simulates a PPT header declared before a tile-part whose first SOP belongs to the next packet.</summary>
    private static void ConsumeBeforeStartMarker()
    {
        ReadOnlySpan<byte> source = [0x80, 0xFF, 0x91, 0x00, 0x04, 0x00, 0x01];
        ReadOnlySpan<Jpeg2000TilePartsLink> links = [new(1, Jpeg2000PacketSequence.StartLength, 0)];
        ReadOnlySpan<Jpeg2000PackedHeadersFragment> fragments = [new(0, 1, 0, 0)];
        var entry = new Jpeg2000TilePartsEntry(new(0, 0, 1), 1, 1, 0, default) { Packed = new(1, 1) };
        var stream = new Jpeg2000PacketStream(source, entry, links, fragments, false, 0);
        scoped var sequence = new Jpeg2000PacketSequence(Jpeg2000PacketMarkers.Start);
        scoped var packet = stream.Open(ref sequence);
        stream.AdvancePacket(packet, new(1, 1));
    }

    /// <summary>Checks the RGBA raster against a native grayscale plane.</summary>
    /// <param name="expected">One expected sample per pixel.</param>
    /// <param name="pixels">The packed RGBA bytes.</param>
    /// <returns>Whether all colour channels and alpha are correct.</returns>
    private static bool MatchesGray(ReadOnlySpan<int> expected, ReadOnlySpan<byte> pixels)
    {
        const int Blue = 2;
        const int Alpha = ImageSize.PixelBytes - 1;
        foreach (var sample in expected)
        {
            if (pixels[0] != sample || pixels[1] != sample || pixels[Blue] != sample || pixels[Alpha] != byte.MaxValue)
            {
                return false;
            }

            pixels = pixels[ImageSize.PixelBytes..];
        }

        return true;
    }

    /// <summary>Recognizes a JPEG 2000 format error without hiding runtime errors.</summary>
    /// <param name="encoded">The malformed image.</param>
    /// <param name="samples">The requested native output.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>Whether decoding reported invalid encoded data.</returns>
    private static bool IsRejected(ReadOnlySpan<byte> encoded, Span<int> samples, CancellationToken token)
    {
        try
        {
            _ = Jpeg2000Decoder.DecodePlanar(encoded, samples, token);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }
}
