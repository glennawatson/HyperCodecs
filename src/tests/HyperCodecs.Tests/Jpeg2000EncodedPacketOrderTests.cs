// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies Part 1 progression, packet delimiters and configurable code-blocks at the encoder entry points.</summary>
public sealed class Jpeg2000EncodedPacketOrderTests
{
    /// <summary>Enables both packet delimiters.</summary>
    private const Jpeg2000PacketMarkers Both = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader;

    /// <summary>Checks the Part 1 packet-header code for two coding passes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WritePassCount_TwoPasses_WritesTwoBitCode()
    {
        const int Passes = 2;
        const byte Expected = 0x80;
        Span<byte> target = stackalloc byte[1];
        var writer = new Jpeg2000EncodePacketHeaderWriter(target);
        Jpeg2000EncodePacket.WritePassCount(ref writer, Passes);
        var bytes = writer.Finish();
        var code = target[0];
        await Assert.That(bytes).IsEqualTo(1);
        await Assert.That(code).IsEqualTo(Expected);
    }

    /// <summary>Reconstructs two mixed-precision planes across explicit precincts and clipped tiles.</summary>
    /// <param name="progression">The order to write and signal in COD.</param>
    /// <param name="zeroDetailPlane">Whether the signed, subsampled plane contains only zeros.</param>
    /// <param name="token">Cancels encoding, marker inspection and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000Progression.LayerResolutionComponentPosition, false)]
    [Arguments(Jpeg2000Progression.ResolutionLayerComponentPosition, false)]
    [Arguments(Jpeg2000Progression.ResolutionPositionComponentLayer, false)]
    [Arguments(Jpeg2000Progression.ResolutionPositionComponentLayer, true)]
    [Arguments(Jpeg2000Progression.PositionComponentResolutionLayer, false)]
    [Arguments(Jpeg2000Progression.ComponentPositionResolutionLayer, false)]
    [Arguments(Jpeg2000Progression.ComponentPositionResolutionLayer, true)]
    public async Task EncodePlanarCodestream_PrecinctProgression_ReconstructsNativeSamples(
        Jpeg2000Progression progression,
        bool zeroDetailPlane,
        CancellationToken token)
    {
        const int Width = 53;
        const int Height = 39;
        const int TileWidth = 19;
        const int TileHeight = 15;
        const int Levels = 3;
        const int Layers = 3;
        const int BlockWidth = 4;
        const int BlockHeight = 8;
        const int Precinct = 16;
        const int Seed = 3967;
        var options = new Jpeg2000EncodingOptions(Levels, new(TileWidth, TileHeight), new(Precinct, Precinct), Layers, 0)
        {
            Progression = progression,
            PacketMarkers = Both,
            CodeBlockSize = new(BlockWidth, BlockHeight),
        };
        var result = RoundTrip(new(Width, Height), options, Seed, zeroDetailPlane, token);
        await Assert.That(result.Matches).IsTrue();
        await Assert.That(result.Coding.Progression).IsEqualTo(progression);
        await Assert.That(result.Coding.Markers).IsEqualTo(Both);
        await Assert.That(result.Coding.BlockSize).IsEqualTo(options.CodeBlockSize);
    }

    /// <summary>Verifies the exact delimiter bytes for empty packets and the SOP restart at each tile-part.</summary>
    /// <param name="markers">The requested markers.</param>
    /// <param name="expected">The terminated packet bytes of one tile-part, expressed as hexadecimal.</param>
    /// <param name="token">Cancels encoding and marker inspection.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000PacketMarkers.None, "0000")]
    [Arguments(Jpeg2000PacketMarkers.Start, "FF910004000000FF910004000100")]
    [Arguments(Jpeg2000PacketMarkers.EndHeader, "00FF9200FF92")]
    [Arguments(Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader, "FF910004000000FF92FF910004000100FF92")]
    public async Task EncodePlanarCodestream_EmptyPackets_WriteRequestedDelimiters(
        Jpeg2000PacketMarkers markers,
        string expected,
        CancellationToken token)
    {
        const int Width = 3;
        const int TileWidth = 2;
        const ushort Layers = 2;
        var size = new ImageSize(Width, 1);
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
        var midpoint = plane.Precision.Midpoint;
        var options = new Jpeg2000EncodingOptions(0, new(TileWidth, 1), default, Layers, 0) { PacketMarkers = markers };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream([midpoint, midpoint, midpoint], size, [plane], options, writer, token);
        var layout = Jpeg2000Header.ReadSize(writer.WrittenSpan);
        var main = Jpeg2000Header.ReadMainHeader(writer.WrittenSpan, layout, token);
        var cursor = main.FirstTile;
        for (var index = 0; index < layout.Grid.Count; index++)
        {
            var tile = Jpeg2000Header.ReadTilePart(writer.WrittenSpan, ref cursor, layout.Grid.Count, token);
            var bytes = Convert.ToHexString(writer.WrittenSpan.Slice(tile.Offset, tile.Length));
            await Assert.That(bytes).IsEqualTo(expected);
        }

        await Assert.That(main.Coding.Markers).IsEqualTo(markers);
    }

    /// <summary>Verifies that SOP numbers advance through 65535 and then start at zero in the same tile-part.</summary>
    /// <param name="token">Cancels writing the marked packets.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarCodestream_ManyMarkedPackets_WrapSopNumber(CancellationToken token)
    {
        const int Width = 2;
        const int SignalledLayerCount = (ushort.MaxValue / Width) + 2;
        const int PacketLength = Jpeg2000PacketSequence.MarkedEmptySize;
        var size = new ImageSize(Width, 1);
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
        var midpoint = plane.Precision.Midpoint;
        var options = new Jpeg2000EncodingOptions(0, size, new(1, 1), SignalledLayerCount, 0) { PacketMarkers = Both };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream([midpoint, midpoint], size, [plane], options, writer, token);
        var layout = Jpeg2000Header.ReadSize(writer.WrittenSpan);
        var cursor = Jpeg2000Header.ReadMainHeader(writer.WrittenSpan, layout, token).FirstTile;
        var tile = Jpeg2000Header.ReadTilePart(writer.WrittenSpan, ref cursor, 1, token);
        var packets = writer.WrittenSpan.Slice(tile.Offset, tile.Length);
        var last = BinaryPrimitives.ReadUInt16BigEndian(packets[((ushort.MaxValue * PacketLength) + sizeof(uint))..]);
        var wrapped = BinaryPrimitives.ReadUInt16BigEndian(packets[(((ushort.MaxValue + 1) * PacketLength) + sizeof(uint))..]);
        await Assert.That(last).IsEqualTo(ushort.MaxValue);
        await Assert.That(wrapped).IsEqualTo((ushort)0);
    }

    /// <summary>Exercises the largest padded horizontal and vertical blocks through the packed JP2 encoder.</summary>
    /// <param name="vertical">Whether the long axis is vertical.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodePackedJp2_MaximumRectangularBlock_IsLossless(bool vertical, CancellationToken token)
    {
        const int LongSide = Jpeg2000Header.MaximumBlockSide;
        const int ShortSide = 1 << Jpeg2000Header.MinimumBlockExponent;
        const int Seed = 861;
        var size = vertical ? new ImageSize(ShortSide, LongSide) : new ImageSize(LongSide, ShortSide);
        var layout = new Jpeg2000PackedLayout(size, 1, Jpeg2000SamplePrecision.ByteBits);
        var samples = new byte[size.Width * size.Height];
        var random = new SeededRandom(Seed);
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (byte)random.Next(byte.MaxValue + 1);
        }

        var writer = new ArrayBufferWriter<byte>();
        var options = new Jpeg2000EncodingOptions(0, size, default, 1, 0) { CodeBlockSize = size, Progression = Jpeg2000Progression.ResolutionPositionComponentLayer };
        Jpeg2000Encoder.EncodePackedJp2(samples, layout, options, default, writer, token);
        var pixels = new int[samples.Length];
        var information = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, pixels, token);
        await Assert.That(information.Size).IsEqualTo(size);
        await Assert.That(pixels.AsSpan().SequenceEqual(Array.ConvertAll(samples, static value => (int)value))).IsTrue();
    }

    /// <summary>Rejects out-of-range markers, progression values and code-block dimensions without publishing output.</summary>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeCodestream_InvalidPacketOptions_WritesNothing(CancellationToken token)
    {
        const int NotPowerOfTwo = 5;
        const int Small = 2;
        const int Block = 4;
        const int Huge = 2048;
        const int OversizedArea = 128;
        const int ReservedProgression = 5;
        var defaults = Jpeg2000EncodingOptions.Default;
        Jpeg2000EncodingOptions[] invalid =
        [
            defaults with { CodeBlockSize = new(Small, Block) },
            defaults with { CodeBlockSize = new(Block, NotPowerOfTwo) },
            defaults with { CodeBlockSize = new(Huge, Block) },
            defaults with { CodeBlockSize = new(OversizedArea, OversizedArea) },
            defaults with { Progression = (Jpeg2000Progression)ReservedProgression },
            defaults with { PacketMarkers = (Jpeg2000PacketMarkers)1 },
        ];
        var writer = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes];
        foreach (var options in invalid)
        {
            await Assert.That(() => Jpeg2000Encoder.EncodeCodestream(pixels, new(1, 1), options, writer, token)).Throws<ArgumentOutOfRangeException>();
        }

        const int Spacing = 3;
        var plane = new Jpeg2000ComponentPlane(new(1, 1), 0, 0, 0, Spacing, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
        var positionOrder = defaults with { Progression = Jpeg2000Progression.ComponentPositionResolutionLayer };
        await Assert.That(() => Jpeg2000Encoder.EncodePlanarCodestream([1], new(Spacing, 1), [plane], positionOrder, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks the allocation bound before either packet writer touches samples or output.</summary>
    /// <param name="token">Cancels code-block encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeBlock_OversizedPaddedBlock_RejectsBeforeWriting(CancellationToken token)
    {
        const int Side = Jpeg2000Header.MaximumBlockSide;
        const byte Unchanged = 0x75;
        var band = new Jpeg2000TileBand(0, 0, Side, Side, Jpeg2000Tile.BandKind.Low, new(1, 0), default);
        byte[] output = [Unchanged];
        await Assert.That(() => Jpeg2000EncodeBlock.WriteBand<short>([], Side, band, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000EncodeCodewords.WriteCodewords<short>([], Side, band, output, [], default, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output[0]).IsEqualTo(Unchanged);
    }

    /// <summary>Fuzzes packet ordering across odd precincts, thin edge tiles and empty component resolutions.</summary>
    /// <param name="token">Cancels generated cases.</param>
    [Test]
    public void EncodePlanarCodestream_GeneratedProgressions_PreserveEveryPlane(CancellationToken token)
    {
        const int Cases = 90;
        const int Side = 33;
        var sizes = Gen.Select(Gen.Int[1, Side], Gen.Int[1, Side], static (width, height) => new ImageSize(width, height));
        Gen.Select(sizes, Gen.Int, static (size, seed) => new GeneratedCase(size, seed))
            .Sample(value => GeneratedImageMatches(value, token), iter: Cases, threads: 1);
    }

    /// <summary>Builds packet settings from a deterministic seed and checks its source planes.</summary>
    /// <param name="value">The reference-grid size and seed.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether the data and signalled coding parameters agree.</returns>
    private static bool GeneratedImageMatches(GeneratedCase value, CancellationToken token)
    {
        const int Tile = 13;
        const int MaximumLayers = 4;
        const int Orders = 5;
        const int Precinct = 8;
        const int Block = 4;
        var random = new SeededRandom(value.Seed);
        var levels = random.Next(Jpeg2000Encoder.MaximumDecompositionLevels + 1);
        var layers = (ushort)(random.Next(MaximumLayers) + 1);
        var options = new Jpeg2000EncodingOptions(levels, new(random.Next(Tile) + 1, random.Next(Tile) + 1), new(Precinct, Precinct), layers, 0)
        {
            Progression = (Jpeg2000Progression)random.Next(Orders),
            PacketMarkers = Both,
            CodeBlockSize = new(Block, Block),
        };
        var result = RoundTrip(value.Size, options, value.Seed, false, token);
        return result.Matches && result.Coding.Progression == options.Progression && result.Coding.Layers == layers;
    }

    /// <summary>Compares the native raster with its independently generated source planes.</summary>
    /// <param name="size">The reference-grid size.</param>
    /// <param name="options">The encoding options.</param>
    /// <param name="seed">The deterministic sample seed.</param>
    /// <param name="zeroDetailPlane">Whether to leave the subsampled signed plane at zero.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The signalled header and whether all sample values matched.</returns>
    private static RoundTripResult RoundTrip(ImageSize size, in Jpeg2000EncodingOptions options, int seed, bool zeroDetailPlane, CancellationToken token)
    {
        const int Half = 2;
        const int Quarter = 4;
        const int SignedBits = 13;
        var smaller = new ImageSize(((size.Width - 1) / Half) + 1, ((size.Height - 1) / Quarter) + 1);
        var area = size.Width * size.Height;
        Jpeg2000ComponentPlane[] planes =
        [
            new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.MaximumNativeBits, false)),
            new(smaller, area, 0, 0, Half, Quarter, new(SignedBits, true)),
        ];
        var samples = new int[area + (smaller.Width * smaller.Height)];
        var random = new SeededRandom(seed);
        foreach (var plane in planes)
        {
            if (plane.Precision.Signed && zeroDetailPlane)
            {
                continue;
            }

            var minimum = plane.Precision.Signed ? -plane.Precision.Midpoint : 0;
            foreach (ref var sample in samples.AsSpan(plane.SampleOffset, plane.Size.Width * plane.Size.Height))
            {
                sample = minimum + random.Next(plane.Precision.Maximum + 1);
            }
        }

        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, token);
        var data = writer.WrittenSpan;
        var layout = Jpeg2000Header.ReadSize(data);
        var main = Jpeg2000Header.ReadMainHeader(data, layout, true, token);
        var decoded = new int[samples.Length];
        _ = Jpeg2000Decoder.DecodePlanar(data, decoded, token);
        return new(main.Coding, decoded.AsSpan().SequenceEqual(samples));
    }

    /// <summary>A generated source raster and encoding seed.</summary>
    /// <param name="Size">The reference-grid dimensions.</param>
    /// <param name="Seed">The sample and layout seed.</param>
    private readonly record struct GeneratedCase(ImageSize Size, int Seed);

    /// <summary>The signalled packet parameters and result of the sample comparison.</summary>
    /// <param name="Coding">The COD fields read after encoding.</param>
    /// <param name="Matches">Whether all decoded values match the source.</param>
    private readonly record struct RoundTripResult(Jpeg2000HeaderCoding Coding, bool Matches);
}
