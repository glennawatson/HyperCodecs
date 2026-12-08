// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks tile delivery without an image-sized decoder workspace.</summary>
public sealed class Jpeg2000PlanarTileTests
{
    /// <summary>Checks that tile-local component origins stitch to the same native samples as full-image decoding.</summary>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    /// <param name="quantization">Zero for reversible or the normalized quantization step for irreversible coding.</param>
    /// <param name="token">Cancels image generation and decoding.</param>
    /// <returns>The exact native sample comparison.</returns>
    [Test]
    [Arguments(0, 0F)]
    [Arguments(1, 0F)]
    [Arguments(0, 0.5F)]
    [Arguments(1, 0.5F)]
    public async Task DecodePlanarTiles_MixedComponents_MatchesFullImage(int reduction, float quantization, CancellationToken token)
    {
        const int Width = 81;
        const int Height = 61;
        const int Side = 35;
        const int Half = 2;
        const int Quarter = 4;
        var shape = new Jpeg2000SubsampledInputOptions(
            new(Width, Height),
            new(Side, Side),
            1,
            Half,
            Jpeg2000Progression.LayerResolutionComponentPosition,
            true,
            true) { QuantizationStep = quantization };
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling = [new(1, 1), new(Half, 1), new(Quarter, Half)];
        Jpeg2000ProgressionVolumesVolume[] volumes =
        [
            new(0, shape.Levels + 1, 0, sampling.Length, 1, Jpeg2000Progression.PositionComponentResolutionLayer),
            new(0, shape.Levels + 1, 0, sampling.Length, shape.Layers, Jpeg2000Progression.ResolutionLayerComponentPosition),
        ];
        var source = Jpeg2000SubsampledInput.Build(shape, sampling, null, new(volumes, true), token);

        await Assert.That(MatchesImage(source, reduction, token)).IsTrue();
    }

    /// <summary>Checks that interleaved tile-parts with packed headers are delivered in raster order.</summary>
    /// <param name="placement">The placement of packet headers.</param>
    /// <param name="token">Cancels image generation and decoding.</param>
    /// <returns>The exact sample and tile order comparisons.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task DecodePlanarTiles_InterleavedTileParts_MatchesReference(int placement, CancellationToken token)
    {
        var image = Jpeg2000PackedHeaderInput.Build((Jpeg2000PackedHeaderInput.Placement)placement, true, token);
        var actual = new int[image.Expected.Length];
        var stitcher = Stitch(image.Data, actual, 0, token);

        await Assert.That(stitcher).IsTrue();
        await Assert.That(actual.AsSpan().SequenceEqual(image.Expected)).IsTrue();
    }

    /// <summary>Checks that empty packets in multiple resolutions deliver signed zero or the unsigned midpoint on every tile.</summary>
    /// <param name="signed">Whether the source component is signed.</param>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The exact native sample assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodePlanarTiles_EmptyMultiresolutionTile_WritesLevelShift(bool signed, CancellationToken token)
    {
        const int Width = 129;
        const int Height = 65;
        const int TileSide = 64;
        const int Levels = 2;
        const int Depth = 12;
        var size = new ImageSize(Width, Height);
        var expected = new int[Width * Height];
        expected.AsSpan().Fill(signed ? 0 : 1 << (Depth - 1));
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = Levels, TileSize = new(TileSide, TileSide) };
        Jpeg2000Encoder.EncodePlanarCodestream(expected, size, [new(size, 0, 0, 0, 1, 1, new(Depth, signed))], options, writer, token);
        var actual = new int[expected.Length];
        actual.AsSpan().Fill(-1);
        var correctSize = Stitch(writer.WrittenSpan, actual, 0, token);

        await Assert.That(correctSize && actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the packed empty-tile output when an explicit COC routes through the sampled decoder.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The packed midpoint and opacity assertions.</returns>
    [Test]
    public async Task Decode_EmptyTileWithComponentCodingOverride_WritesOpaqueGray(CancellationToken token)
    {
        const int Side = 9;
        const int Depths = 2;
        var size = new ImageSize(Side, Side);
        var expected = new int[Side * Side];
        expected.AsSpan().Fill(Jpeg2000SubsampledInput.Midpoint);
        var raw = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = Depths };
        Jpeg2000Encoder.EncodePlanarCodestream(expected, size, [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))], options, raw, token);
        var main = Jpeg2000Header.ReadMainHeader(raw.WrittenSpan, Jpeg2000Header.ReadSize(raw.WrittenSpan), token);

        var image = new ArrayBufferWriter<byte>();
        image.Write(raw.WrittenSpan[..main.FirstTile]);
        image.Write<byte>([0xFF, 0x53, 0, 0x09, 0, 0, Depths, 0x04, 0x04, 0, 1]);
        image.Write(raw.WrittenSpan[main.FirstTile..]);
        var raster = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(image.WrittenMemory, raster, token);

        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(IsOpaqueMidpoint(raster)).IsTrue();
    }

    /// <summary>Checks that tile-part headers carrying progression changes still deliver the same tiles as full-image decoding.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanarTiles_TileHeaderOverrides_MatchesFullImage(CancellationToken token)
    {
        const int Width = 21;
        const int Height = 17;
        const int TileWidth = 11;
        const int TileHeight = 9;
        const ushort Layers = 3;
        const int Spacing = 2;
        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(TileWidth, TileHeight), 1, Layers, Jpeg2000Progression.LayerResolutionComponentPosition, false, true);
        Jpeg2000ProgressionVolumesVolume[] volumes = [new(0, Layers, 0, Layers, Layers, Jpeg2000Progression.ComponentPositionResolutionLayer)];
        var source = Jpeg2000SubsampledInput.Build(shape, [new(1, 1), new(Spacing, 1), new(1, Spacing)], null, new(volumes, true), token);

        await Assert.That(MatchesFullImage(source, token)).IsTrue();
    }

    /// <summary>Checks that a tile-part header marker that overrides the main header still delivers the same tiles.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanarTiles_TileHeaderRegionMarker_MatchesFullImage(CancellationToken token)
    {
        const ushort RegionOfInterest = 0xFF5E;
        var source = Jpeg2000HeaderInput.AddTile(Jpeg2000HeaderInput.Baseline(token), RegionOfInterest, 0, 0, 0);

        await Assert.That(MatchesFullImage(source, token)).IsTrue();
    }

    /// <summary>Checks that decoding with neither a tile nor a row consumer reads every tile and delivers nothing.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NoConsumers_DiscardsTheTiles(CancellationToken token)
    {
        const int Side = 16;
        const int TileSide = 8;
        var size = new ImageSize(Side, Side);
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(TileSide, TileSide) };
        Jpeg2000Encoder.EncodeCodestream(new byte[size.RedGreenBlueAlphaByteCount], size, options, writer, token);

        await Assert.That(DiscardTiles(writer.WrittenSpan.ToArray(), token)).IsEqualTo(0);
    }

    /// <summary>Checks clipped and empty tile bounds under reduction across generated tile sizes.</summary>
    /// <param name="token">Cancels image generation and decoding.</param>
    [Test]
    public void DecodePlanarTiles_GeneratedTileSizes_MatchesFullImage(CancellationToken token)
    {
        const int MaximumSide = 17;
        const int MaximumTile = 9;
        const int Iterations = 48;
        var shapes = Gen.Select(
            Gen.Int[1, MaximumTile],
            Gen.Int[1, MaximumSide],
            Gen.Int[1, MaximumSide],
            static (tile, width, height) => new Jpeg2000SubsampledInputOptions(new(width, height), new(tile, tile), 1, 1, Jpeg2000Progression.LayerResolutionComponentPosition, false, false));
        shapes.Sample(
            shape =>
            {
                var source = Jpeg2000SubsampledInput.Build(shape, [new(1, 1)], token);
                return MatchesImage(source, 1, token);
            },
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Checks that cancellation after one tile stops further callbacks.</summary>
    /// <param name="token">Cancels test input generation.</param>
    /// <returns>The cancellation and delivered tile assertions.</returns>
    [Test]
    public async Task DecodePlanarTiles_CancelledByHandler_StopsDecoding(CancellationToken token)
    {
        var image = Jpeg2000PackedHeaderInput.Build(Jpeg2000PackedHeaderInput.Placement.Main, true, token);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var callbacks = 0;
        await Assert.That(() => Jpeg2000Decoder.DecodePlanarTiles(
            image.Data,
            0,
            (Jpeg2000PlanarTile _, ref int delivered, CancellationToken _) =>
            {
                delivered++;
                cancellation.Cancel();
            },
            ref callbacks,
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(callbacks).IsEqualTo(1);
    }

    /// <summary>Checks that each packed pixel contains a gray midpoint and full opacity.</summary>
    /// <param name="raster">The packed RGBA8 pixels.</param>
    /// <returns>Whether all pixels match the expected empty-tile colour.</returns>
    private static bool IsOpaqueMidpoint(ReadOnlySpan<byte> raster)
    {
        ReadOnlySpan<byte> midpoint = [Jpeg2000SubsampledInput.Midpoint, Jpeg2000SubsampledInput.Midpoint, Jpeg2000SubsampledInput.Midpoint, byte.MaxValue];
        for (var offset = 0; offset < raster.Length; offset += midpoint.Length)
        {
            if (!raster.Slice(offset, midpoint.Length).SequenceEqual(midpoint))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reassembles tiles and compares them to the full-image path.</summary>
    /// <param name="source">The generated image.</param>
    /// <param name="reduction">The requested wavelet reduction.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the layouts and every output sample match.</returns>
    private static bool MatchesImage(ReadOnlySpan<byte> source, int reduction, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> descriptors = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var information = Jpeg2000Decoder.GetPlanarInformation(source, descriptors, reduction, token);
        var expected = new int[information.SampleCount];
        var actual = new int[information.SampleCount];
        actual.AsSpan().Fill(-1);
        _ = Jpeg2000Decoder.DecodePlanar(source, expected, reduction, token);
        return Stitch(source, actual, reduction, token) && actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Decodes every tile without a consumer.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The state value, which no consumer changes.</returns>
    private static int DiscardTiles(byte[] source, CancellationToken token)
    {
        var state = 0;
        Jpeg2000PlanarTilesSink<int> sink = new(null, null, 0);
        Jpeg2000PlanarTiles.Decode(source, Jpeg2000Header.ReadSize(source), 0, sink, ref state, token);
        return state;
    }

    /// <summary>Compares stitched tiles with the full-image decode of the same codestream.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether both decodes produce identical samples.</returns>
    private static bool MatchesFullImage(byte[] source, CancellationToken token)
    {
        var descriptors = new Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var information = Jpeg2000Decoder.GetPlanarInformation(source, descriptors, token);
        var expected = new int[information.SampleCount];
        var actual = new int[information.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(source, expected, token);
        return Stitch(source, actual, 0, token) && actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Writes tiles into the corresponding locations in a full native raster.</summary>
    /// <param name="source">The generated image.</param>
    /// <param name="destination">The planar output raster.</param>
    /// <param name="reduction">The requested wavelet reduction.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether all tiles were delivered in raster order with the expected geometry.</returns>
    private static bool Stitch(ReadOnlySpan<byte> source, Span<int> destination, int reduction, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> descriptors = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var layout = Jpeg2000Decoder.GetPlanarInformation(source, descriptors, reduction, token);
        var state = new TileStitcher(destination, descriptors[..layout.Components]);
        var size = Jpeg2000Decoder.DecodePlanarTiles(source, reduction, CopyTile, ref state, token);
        return size == layout.Size && state.NextTile > 0;
    }

    /// <summary>Places one tile in the output plane ranges using the absolute reduced coordinates.</summary>
    /// <param name="tile">The tile and its native samples.</param>
    /// <param name="state">The expected image layout and output buffer.</param>
    /// <param name="token">Cancels copying.</param>
    /// <exception cref="InvalidDataException">A callback supplied invalid geometry or delivered a duplicate tile.</exception>
    private static void CopyTile(scoped Jpeg2000PlanarTile tile, scoped ref TileStitcher state, CancellationToken token)
    {
        if (tile.Index < state.NextTile || tile.Samples.Length != tile.Layout.SampleCount || tile.Layout.Components != state.Planes.Length)
        {
            throw new InvalidDataException("The decoded tile geometry or order is invalid.");
        }

        state.NextTile = tile.Index + 1;
        var planes = tile.Planes;
        for (var component = 0; component < planes.Length; component++)
        {
            token.ThrowIfCancellationRequested();
            var block = planes[component];
            var plane = state.Planes[component];
            var offset = plane.SampleOffset + ((int)(block.Top - plane.Top) * plane.Size.Width) + (int)(block.Left - plane.Left);
            for (var row = 0; row < block.Size.Height; row++)
            {
                tile.Samples.Slice(block.SampleOffset + (row * block.Size.Width), block.Size.Width).CopyTo(state.Samples[(offset + (row * plane.Size.Width))..]);
            }
        }
    }

    /// <summary>The caller-maintained native output state.</summary>
    /// <param name="samples">The full output raster.</param>
    /// <param name="planes">The full plane origins and offsets.</param>
    private ref struct TileStitcher(Span<int> samples, ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        /// <summary>Gets the full destination raster.</summary>
        internal readonly Span<int> Samples { get; } = samples;

        /// <summary>Gets the image plane descriptors.</summary>
        internal readonly ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; } = planes;

        /// <summary>Gets or sets the next allowed raster tile index.</summary>
        internal int NextTile { get; set; }
    }
}
