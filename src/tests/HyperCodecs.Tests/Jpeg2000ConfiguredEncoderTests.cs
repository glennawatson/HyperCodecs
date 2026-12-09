// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks Part 1 encoding with tile, precinct, layer and quantization settings.</summary>
public sealed class Jpeg2000ConfiguredEncoderTests
{
    /// <summary>Checks that choosing the default options keeps the legacy byte stream.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task for the equality assertion.</returns>
    [Test]
    public async Task EncodeJp2_DefaultOptions_MatchesExistingOverload(CancellationToken token)
    {
        const int Side = 11;
        const int Levels = 2;
        var size = new ImageSize(Side, Side);
        var pixels = CreateRaster(size);
        var expected = new ArrayBufferWriter<byte>();
        var actual = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeJp2(pixels, size, Levels, expected, token);
        Jpeg2000Encoder.EncodeJp2(pixels, size, Jpeg2000EncodingOptions.Default with { DecompositionLevels = Levels }, actual, token);
        await Assert.That(actual.WrittenSpan.SequenceEqual(expected.WrittenSpan)).IsTrue();
    }

    /// <summary>Checks the configured COD precinct entries and odd reference-grid origins.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task for the header and pixel assertions.</returns>
    [Test]
    public async Task EncodeCodestream_OddTilesAndDistinctPrecincts_RoundTrips(CancellationToken token)
    {
        const int Width = 21;
        const int Height = 17;
        const int TileWidth = 7;
        const int TileHeight = 5;
        const int Levels = 2;
        const int Layers = 3;
        const int DetailWidth = 4;
        const int DetailHeight = 2;
        const int FineWidth = 8;
        const int FineHeight = 4;
        var size = new ImageSize(Width, Height);
        ImageSize[] sizes = [new(1, 1), new(DetailWidth, DetailHeight), new(FineWidth, FineHeight)];
        var options = new Jpeg2000EncodingOptions(Levels, new(TileWidth, TileHeight), default, Layers, 0) { ResolutionPrecinctSizes = sizes };
        var pixels = CreateRaster(size);
        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeCodestream(pixels, size, options, encoded, token);
        var layout = Jpeg2000Header.ReadSize(encoded.WrittenSpan);
        var header = Jpeg2000Header.ReadMainHeader(encoded.WrittenSpan, layout, token);
        await Assert.That(layout.Grid.MaximumTileSize).IsEqualTo(options.TileSize);
        await Assert.That(header.Coding.Layers).IsEqualTo((ushort)Layers);
        await Assert.That(header.Coding.Precincts.Get(0)).IsEqualTo(sizes[0]);
        await Assert.That(header.Coding.Precincts.Get(1)).IsEqualTo(sizes[1]);
        await Assert.That(header.Coding.Precincts.Get(Levels)).IsEqualTo(sizes[Levels]);
        await AssertPixelsAsync(encoded.WrittenMemory, pixels, size, token);
    }

    /// <summary>Checks tag trees with more than one leaf in a precinct.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task for the pixel assertions.</returns>
    [Test]
    public Task EncodeJp2_MultipleCodeBlocksInOnePrecinct_PreservesOpacity(CancellationToken token)
    {
        const int Width = 137;
        const int Height = 9;
        const int TileHeight = 5;
        const ushort Layers = 4;
        const int Alpha = ImageSize.PixelBytes - 1;
        var size = new ImageSize(Width, Height);
        var pixels = CreateRaster(size);
        pixels[Alpha] = 0;
        var options = new Jpeg2000EncodingOptions(0, new(Width, TileHeight), default, Layers, 0);
        return AssertJp2RoundTripAsync(pixels, size, options, token);
    }

    /// <summary>Verifies progression and markers on a shared RGBA grid with clipped tiles.</summary>
    /// <param name="progression">The order in which the four shared-grid components are written.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000Progression.ResolutionLayerComponentPosition)]
    [Arguments(Jpeg2000Progression.PositionComponentResolutionLayer)]
    public Task EncodeJp2_MarkedProgression_PreservesRedGreenBlueAlpha(Jpeg2000Progression progression, CancellationToken token)
    {
        const int Width = 39;
        const int Height = 31;
        const int Tile = 11;
        const int Levels = 2;
        const int Layers = 3;
        const int Precinct = 8;
        const int BlockSide = 4;
        var size = new ImageSize(Width, Height);
        var options = new Jpeg2000EncodingOptions(Levels, new(Tile, Tile), new(Precinct, Precinct), Layers, 0)
        {
            Progression = progression,
            PacketMarkers = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader,
            CodeBlockSize = new(BlockSide, BlockSide),
        };
        return AssertJp2RoundTripAsync(CreateRaster(size), size, options, token);
    }

    /// <summary>Checks that later packets contribute additional passes, rather than only declaring extra layers.</summary>
    /// <param name="token">Cancels encoding and parsing.</param>
    /// <returns>A task for the packet and pixel assertions.</returns>
    [Test]
    public async Task EncodeCodestream_FourQualityLayers_DistributesActualCodingPasses(CancellationToken token)
    {
        const ushort Layers = 4;
        const int LaterPasses = 6;
        var size = new ImageSize(1, 1);
        byte[] pixels = [0x25, 0x80, 0x80, byte.MaxValue];
        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeCodestream(pixels, size, Jpeg2000EncodingOptions.Default with { QualityLayers = Layers }, encoded, token);
        var passes = ReadSingleBlockLayers(encoded.WrittenSpan, token);
        ReadOnlySpan<int> expected = [1, LaterPasses, LaterPasses, LaterPasses];
        await Assert.That(passes.AsSpan().SequenceEqual(expected)).IsTrue();
        await AssertPixelsAsync(encoded.WrittenMemory, pixels, size, token);
    }

    /// <summary>Checks scalar quantization, the irreversible marker and a bounded reconstruction error.</summary>
    /// <param name="levels">The number of 9/7 decomposition levels.</param>
    /// <param name="layers">The number of quality layers.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task for the header and precision assertions.</returns>
    [Test]
    [Arguments(0, 1)]
    [Arguments(2, 1)]
    [Arguments(2, 4)]
    public async Task EncodeCodestream_Irreversible_UsesQuantizedCoefficients(int levels, int layers, CancellationToken token)
    {
        const int Width = 29;
        const int Height = 19;
        const int TileWidth = 13;
        const int TileHeight = 9;
        const int Precinct = 8;
        const int Step = 8;
        const int MaximumSampleError = 24;
        const int QuantizationStyleMask = 0x1F;
        const int ExpoundedStyle = 2;
        var size = new ImageSize(Width, Height);
        var pixels = CreateRaster(size);
        var options = new Jpeg2000EncodingOptions(levels, new(TileWidth, TileHeight), new(Precinct, Precinct), (ushort)layers, Step);
        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeCodestream(pixels, size, options, encoded, token);
        var layout = Jpeg2000Header.ReadSize(encoded.WrittenSpan);
        var header = Jpeg2000Header.ReadMainHeader(encoded.WrittenSpan, layout, token);
        var maximumError = DecodeMaximumError(encoded.WrittenMemory, pixels, token);
        await Assert.That(header.Coding.Irreversible).IsTrue();
        await Assert.That(encoded.WrittenSpan[header.QuantizationOffset] & QuantizationStyleMask).IsEqualTo(ExpoundedStyle);
        await Assert.That(maximumError).IsGreaterThan(0);
        await Assert.That(maximumError).IsLessThanOrEqualTo(MaximumSampleError);
    }

    /// <summary>Checks bounded generated layouts, clipped tiles and random component values.</summary>
    /// <param name="token">Cancels sampling and codec work.</param>
    /// <returns>A task for the generated round-trip assertions.</returns>
    [Test]
    public Task EncodeJp2_GeneratedTileAndPrecinctLayouts_PreserveAllSamples(CancellationToken token)
    {
        const int MaximumSide = 21;
        const int MaximumLevels = 3;
        const int Samples = 96;
        const string Seed = "0N0XIzNsQ0O2";
        var shapes = Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], Gen.Int[0, MaximumLevels], static (width, height, levels) => new Shape(new(width, height), levels));
        var cases = shapes.SelectMany(static shape => Gen.Select(
            Gen.Byte.Array[shape.Size.RedGreenBlueAlphaByteCount],
            Gen.Int[1, shape.Size.Width],
            Gen.Int[1, shape.Size.Height],
            Gen.Byte,
            (pixels, width, height, flags) => new Sample(pixels, shape.Size, GetOptions(shape.Levels, new(width, height), flags))));
        return cases.SampleAsync(sample => AssertJp2RoundTripAsync(sample.Pixels, sample.Size, sample.Options, token), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Checks that cancellation stops a valid configured write before it commits bytes.</summary>
    /// <returns>A task for the cancellation and output assertions.</returns>
    [Test]
    public async Task EncodeCodestream_Cancelled_WritesNothing()
    {
        const ushort Layers = 3;
        var pixels = new byte[ImageSize.PixelBytes];
        var output = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { QualityLayers = Layers };
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => Jpeg2000Encoder.EncodeCodestream(pixels, new(1, 1), options, output, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects invalid settings without committing bytes to the writer.</summary>
    /// <param name="tileSide">The nominal tile side.</param>
    /// <param name="precinctSide">The explicit precinct side.</param>
    /// <param name="layers">The number of quality layers.</param>
    /// <param name="step">The quantization step.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task for the exception and output assertions.</returns>
    [Test]
    [Arguments(0, 2, 1, 0F)]
    [Arguments(1, 1, 1, 0F)]
    [Arguments(1, 3, 1, 0F)]
    [Arguments(1, 2, 0, 0F)]
    [Arguments(1, 2, 1, float.NaN)]
    [Arguments(1, 2, 1, float.PositiveInfinity)]
    public async Task EncodeJp2_InvalidOptions_WritesNothing(int tileSide, int precinctSide, int layers, float step, CancellationToken token)
    {
        var options = new Jpeg2000EncodingOptions(1, new(tileSide, tileSide), new(precinctSide, precinctSide), (ushort)layers, step);
        var output = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes];
        await Assert.That(() => Jpeg2000Encoder.EncodeJp2(pixels, new(1, 1), options, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Encodes straight-alpha JP2 and checks the complete output.</summary>
    /// <param name="pixels">The packed source pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The encoding options.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task for the round-trip assertions.</returns>
    private static Task AssertJp2RoundTripAsync(byte[] pixels, ImageSize size, in Jpeg2000EncodingOptions options, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeJp2(pixels, size, options, writer, token);
        return AssertPixelsAsync(writer.WrittenMemory, pixels, size, token);
    }

    /// <summary>Compares the dimensions and all reconstructed samples.</summary>
    /// <param name="encoded">The raw codestream or JP2 bytes.</param>
    /// <param name="pixels">The original samples.</param>
    /// <param name="size">The expected dimensions.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task for the reconstruction assertions.</returns>
    private static async Task AssertPixelsAsync(ReadOnlyMemory<byte> encoded, byte[] pixels, ImageSize size, CancellationToken token)
    {
        var decoded = new byte[pixels.Length];
        await Assert.That(ImageDecoders.Decode(encoded, decoded, token)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Counts the terminated passes in each layer of the one-pixel red component fixture.</summary>
    /// <param name="encoded">The complete raw codestream.</param>
    /// <param name="token">Cancels reading headers.</param>
    /// <returns>The pass count of each successive red packet.</returns>
    private static int[] ReadSingleBlockLayers(ReadOnlySpan<byte> encoded, CancellationToken token)
    {
        const int EmptyComponents = Jpeg2000Header.ColorComponents - 1;
        var layout = Jpeg2000Header.ReadSize(encoded);
        var header = Jpeg2000Header.ReadMainHeader(encoded, layout, token);
        var cursor = header.FirstTile;
        var tile = Jpeg2000Header.ReadTilePart(encoded, ref cursor, layout.Grid.Count, token);
        var packets = encoded.Slice(tile.Offset, tile.Length);
        var counts = new int[header.Coding.Layers];
        var lengthBits = Jpeg2000Packet.InitialLengthBits;
        for (var layer = 0; layer < counts.Length; layer++)
        {
            var reader = new Jpeg2000PacketHeaderBits(packets);
            _ = reader.ReadBits(EmptyComponents); // Packet presence and first inclusion or continuation.
            if (layer == 0)
            {
                _ = reader.ReadUnary(0, Jpeg2000EncodePacket.ByteNominalPlanes);
            }

            var count = Jpeg2000Packet.ReadPasses(ref reader);
            counts[layer] = count;
            Jpeg2000Packet.ReadLengthIncrement(ref reader, ref lengthBits);
            var bytes = 0;
            for (var index = 0; index < count; index++)
            {
                bytes += Jpeg2000Packet.ReadSegmentLength(ref reader, 1, lengthBits);
            }

            packets = packets[(reader.EndHeader(false) + bytes + EmptyComponents)..];
        }

        return counts;
    }

    /// <summary>Computes the maximum absolute error across the packed decoded samples.</summary>
    /// <param name="encoded">The raw codestream.</param>
    /// <param name="pixels">The uncompressed input samples.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The largest sample difference.</returns>
    private static int DecodeMaximumError(ReadOnlyMemory<byte> encoded, byte[] pixels, CancellationToken token)
    {
        var decoded = new byte[pixels.Length];
        _ = ImageDecoders.Decode(encoded, decoded, token);
        var maximum = 0;
        for (var index = 0; index < pixels.Length; index++)
        {
            maximum = Math.Max(maximum, Math.Abs(decoded[index] - pixels[index]));
        }

        return maximum;
    }

    /// <summary>Creates nonconstant opaque RGB ramps with no period across tile boundaries.</summary>
    /// <param name="size">The raster dimensions.</param>
    /// <returns>The packed straight-alpha source.</returns>
    private static byte[] CreateRaster(ImageSize size)
    {
        const int Blue = 2;
        const int Alpha = ImageSize.PixelBytes - 1;
        const int Ramp = 3;
        const int Bias = 11;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var row = 0; row < size.Height; row++)
        {
            for (var column = 0; column < size.Width; column++)
            {
                var offset = ((row * size.Width) + column) * ImageSize.PixelBytes;
                pixels[offset] = (byte)(Bias + (column * Ramp));
                pixels[offset + 1] = (byte)(Bias + (row * Ramp));
                pixels[offset + Blue] = (byte)(Bias + row + column);
                pixels[offset + Alpha] = byte.MaxValue;
            }
        }

        return pixels;
    }

    /// <summary>Maps generated bits to small precinct exponents and quality-layer counts.</summary>
    /// <param name="levels">The number of decompositions.</param>
    /// <param name="tile">The nominal tile dimensions.</param>
    /// <param name="flags">The precinct exponent and layer selection bits.</param>
    /// <returns>The lossless encoder settings.</returns>
    private static Jpeg2000EncodingOptions GetOptions(int levels, ImageSize tile, byte flags)
    {
        const int Pair = 2;
        const int PairMask = 0x03;
        const int LayerShift = Pair + Pair;
        var x = 1 << ((flags & PairMask) + 1);
        var y = 1 << (((flags >> Pair) & PairMask) + 1);
        var layers = ((flags >> LayerShift) & PairMask) + 1;
        return new(levels, tile, new(x, y), (ushort)layers, 0);
    }

    /// <summary>Holds generated image dimensions and transform depth.</summary>
    /// <param name="Size">The full image size.</param>
    /// <param name="Levels">The transform depth.</param>
    private readonly record struct Shape(ImageSize Size, int Levels);

    /// <summary>Holds one generated encoding case.</summary>
    /// <param name="Pixels">The packed RGBA8 samples.</param>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Options">The tile, precinct and layer settings.</param>
    private readonly record struct Sample(byte[] Pixels, ImageSize Size, Jpeg2000EncodingOptions Options);
}
