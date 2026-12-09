// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies JPEG 2000 progression order changes across components, resolutions and quality layers.</summary>
public sealed class Jpeg2000ProgressionVolumeTests
{
    /// <summary>The fixture's three component sample spacings.</summary>
    private static readonly Jpeg2000SubsampledInputSampling[] Mixed = [new(1, 1), new(2, 1), new(1, 2)];

    /// <summary>Verifies every packet order with overlapping volumes, both in the main header and across tile-parts.</summary>
    /// <param name="order">The second volume's progression order.</param>
    /// <param name="tileMarkers">Whether to use one POC marker per tile-part.</param>
    /// <param name="token">Cancels vector generation and decoding.</param>
    /// <returns>The exact native sample comparisons.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(0, true)]
    [Arguments(1, false)]
    [Arguments(1, true)]
    [Arguments(2, false)]
    [Arguments(2, true)]
    [Arguments(3, false)]
    [Arguments(3, true)]
    [Arguments(4, false)]
    [Arguments(4, true)]
    public async Task DecodePlanar_OverlappingVolumes_ReadsEachPacketOnce(int order, bool tileMarkers, CancellationToken token)
    {
        const int Decompositions = 2;
        const byte SmallerPrecincts = 0x33;
        var shape = FixtureShape();
        var style = new Jpeg2000SubsampledInputComponentStyle(1, Decompositions, SmallerPrecincts, 0);
        var source = Jpeg2000SubsampledInput.Build(shape, Mixed, style, new(Volumes((Jpeg2000Progression)order), tileMarkers), token);
        var reference = Jpeg2000SubsampledInput.Build(shape, Mixed, style, token);
        await Assert.That(Matches(source, reference, 0, token)).IsTrue();
        await Assert.That(Matches(source, reference, 1, token)).IsTrue();
    }

    /// <summary>Verifies first tile-part POC precedence over a contradictory main-header POC and the COD default.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The exact sample comparison.</returns>
    [Test]
    public async Task DecodePlanar_TileProgressions_OverrideTheMainProgression(CancellationToken token)
    {
        var shape = FixtureShape();
        var source = Jpeg2000SubsampledInput.Build(shape, Mixed, null, new(Volumes(Jpeg2000Progression.ComponentPositionResolutionLayer), true), token);
        var reference = Jpeg2000SubsampledInput.Build(shape, Mixed, token);
        ReadOnlySpan<byte> mainProgressionOrderChange = [0xFF, 0x5F, 0, 0x09, 0, 0, 0, 0x01, 0x01, 0x03, 0];
        var withMain = InsertMainMarker(source, mainProgressionOrderChange, token);
        await Assert.That(Matches(withMain, reference, 0, token)).IsTrue();
    }

    /// <summary>Checks that a progression with broad end bounds visits only packets present in the image.</summary>
    /// <param name="componentEnd">An explicit component end or the zero encoding of 256.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact reconstruction assertion.</returns>
    [Test]
    [Arguments(byte.MaxValue)]
    [Arguments((byte)0)]
    public async Task DecodePlanar_ProgressionEndBeyondImage_ClipsToAvailablePackets(byte componentEnd, CancellationToken token)
    {
        const int MaximumResolutionEnd = Jpeg2000Header.MaximumDecodedLevels + 1;
        var shape = FixtureShape();
        var reference = Jpeg2000SubsampledInput.Build(shape, Mixed, token);
        ReadOnlySpan<byte> progression = [0xFF, 0x5F, 0, 0x09, 0, 0, byte.MaxValue, byte.MaxValue, MaximumResolutionEnd, componentEnd, (byte)Jpeg2000Progression.LayerResolutionComponentPosition];
        var source = InsertMainMarker(reference, progression, token);
        await Assert.That(Matches(source, reference, 0, token)).IsTrue();
    }

    /// <summary>Checks that nonempty refinement contributions remain available when a later volume revisits a precinct.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact reconstruction assertion.</returns>
    [Test]
    public async Task DecodePlanar_LaterVolumeRefinesCodeBlocks_PreservesSamples(CancellationToken token)
    {
        const int Side = 17;
        const int LayerCount = 3;
        const int Cycle = 19;
        var size = new ImageSize(Side, Side);
        var expected = new int[Side * Side];
        for (var index = 0; index < expected.Length; index++)
        {
            expected[index] = (byte)(index * Cycle);
        }

        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { QualityLayers = LayerCount };
        Jpeg2000Encoder.EncodePlanarCodestream(expected, size, [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))], options, writer, token);
        var source = InsertMainMarker(
            writer.WrittenSpan,
            [
                0xFF, 0x5F, 0, 0x10, 0, 0, 0, 1, 1, 1, (byte)Jpeg2000Progression.ComponentPositionResolutionLayer, 0, 0, 0, LayerCount, 1, 1,
                (byte)Jpeg2000Progression.ResolutionLayerComponentPosition,
            ],
            token);
        var actual = new int[expected.Length];
        _ = Jpeg2000Decoder.DecodePlanar(source, actual, token);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies that explicitly ordered packets can still use separate main or tile-part header bytes.</summary>
    /// <param name="packing">The placement of the packed headers.</param>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The exact sample comparison.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task DecodePlanar_PackedHeadersAndPoc_PreservesSamples(int packing, CancellationToken token)
    {
        var image = Jpeg2000PackedHeaderInput.Build((Jpeg2000PackedHeaderInput.Placement)packing, true, token);
        ReadOnlySpan<byte> mainProgressionOrderChange = [0xFF, 0x5F, 0, 0x10, 0, 0, 0, 0x03, 0x01, 0x01, 0x04, 0, 0, 0, 0x05, 0x01, 0x01, 0x02];
        var source = InsertMainMarker(image.Data, mainProgressionOrderChange, token);
        var samples = new int[image.Expected.Length];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.AsSpan().SequenceEqual(image.Expected)).IsTrue();
    }

    /// <summary>Rejects duplicate declarations, incomplete coverage, invalid bounds and unknown order values.</summary>
    /// <param name="token">Cancels the malformed-stream checks.</param>
    /// <returns>The format error assertions.</returns>
    [Test]
    public async Task DecodePlanar_InvalidProgressionVolumes_RejectsBeforeRendering(CancellationToken token)
    {
        var shape = FixtureShape();
        var source = Jpeg2000SubsampledInput.Build(shape, Mixed, null, new(Volumes(Jpeg2000Progression.PositionComponentResolutionLayer), false), token);
        var header = Jpeg2000Header.ReadMainHeader(source, Jpeg2000Header.ReadSize(source), validatedPrecision: true, token);
        var marker = header.Progression - sizeof(ushort);
        var duplicate = InsertMainMarker(source, source.AsSpan(marker, header.FirstTile - marker), token);
        var samples = NewWorkspace(shape.Size);
        await Assert.That(Rejects(duplicate, samples, token)).IsTrue();

        const int ThirdVolume = 2 * Jpeg2000ProgressionVolumes.VolumeBytes;
        var layerEnd = header.Progression + sizeof(ushort) + ThirdVolume + sizeof(ushort);
        var incomplete = source.AsSpan().ToArray();
        incomplete[layerEnd + 1] = 1;
        await Assert.That(Rejects(incomplete, samples, token)).IsTrue();

        var orderOffset = header.Progression + sizeof(ushort) + Jpeg2000ProgressionVolumes.VolumeBytes - 1;
        const int Mutations = 100;
        Gen.Byte[(byte)Jpeg2000Progression.ComponentPositionResolutionLayer + 1, byte.MaxValue].Sample(
            order =>
            {
                var badOrder = source.AsSpan().ToArray();
                badOrder[orderOffset] = order;
                return Rejects(badOrder, samples, token);
            },
            iter: Mutations,
            threads: 1);
    }

    /// <summary>Rejects a tile that has complete packet bodies for its declaration but no declaration for the remaining layers.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The format error assertion.</returns>
    [Test]
    public async Task DecodePlanar_ProgressionOmitsLayers_RejectsImage(CancellationToken token)
    {
        var shape = FixtureShape();
        var volume = new Jpeg2000ProgressionVolumesVolume(0, shape.Levels + 1, 0, Mixed.Length, 1, Jpeg2000Progression.LayerResolutionComponentPosition);
        var source = Jpeg2000SubsampledInput.Build(shape, Mixed, null, new([volume], false), token);

        await Assert.That(Rejects(source, NewWorkspace(shape.Size), token)).IsTrue();
    }

    /// <summary>Checks the sampling constraint of the declared order instead of the default COD order.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The format error assertion.</returns>
    [Test]
    public async Task DecodePlanar_SpatialProgressionWithNonDyadicSampling_RejectsImage(CancellationToken token)
    {
        const byte Third = 3;
        var shape = FixtureShape();
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling = [new(1, 1), new(Third, 1)];
        var volume = new Jpeg2000ProgressionVolumesVolume(0, shape.Levels + 1, 0, sampling.Length, shape.Layers, Jpeg2000Progression.PositionComponentResolutionLayer);
        var source = Jpeg2000SubsampledInput.Build(shape, sampling, null, new([volume], false), token);

        await Assert.That(Rejects(source, NewWorkspace(shape.Size), token)).IsTrue();
    }

    /// <summary>Checks that POC in a continuation cannot supply packets preceding that declaration.</summary>
    /// <param name="missingFirstDeclaration">Whether to remove the first declaration instead of making it empty.</param>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The format error assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodePlanar_ProgressionDeclaredAfterItsPackets_RejectsImage(bool missingFirstDeclaration, CancellationToken token)
    {
        const byte BeyondTileDepth = 31;
        const int ResolutionEnd = 4;
        const byte CommentMarker = 0x64;
        var shape = FixtureShape();
        var source = Jpeg2000SubsampledInput.Build(shape, Mixed, null, new(Volumes(Jpeg2000Progression.ComponentPositionResolutionLayer), true), token);
        var layout = Jpeg2000Header.ReadSize(source);
        var cursor = Jpeg2000Header.ReadMainHeader(source, layout, validatedPrecision: true, token).FirstTile;
        var tile = Jpeg2000Header.ReadTilePart(source, ref cursor, layout.Grid.Count, token);
        if (missingFirstDeclaration)
        {
            source[tile.Overrides.Progression - 1] = CommentMarker;
        }
        else
        {
            var fields = tile.Overrides.Progression + sizeof(ushort);
            source[fields] = BeyondTileDepth;
            source[fields + ResolutionEnd] = BeyondTileDepth + 1;
        }

        var samples = NewWorkspace(shape.Size);
        await Assert.That(Rejects(source, samples, token)).IsTrue();
    }

    /// <summary>Checks that a continuation tile-part without its own POC does not stop the later declarations from being found.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_ContinuationWithoutDeclaration_IsSkipped(CancellationToken token)
    {
        const byte CommentMarker = 0x64;
        var shape = FixtureShape();
        var source = Jpeg2000SubsampledInput.Build(shape, Mixed, null, new(Volumes(Jpeg2000Progression.ComponentPositionResolutionLayer), true), token);
        var layout = Jpeg2000Header.ReadSize(source);
        var cursor = Jpeg2000Header.ReadMainHeader(source, layout, validatedPrecision: true, token).FirstTile;
        var declarations = new List<int>();
        while (cursor < source.Length - sizeof(ushort))
        {
            var tile = Jpeg2000Header.ReadTilePart(source, ref cursor, layout.Grid.Count, token);
            if (tile.Overrides.Progression != 0)
            {
                declarations.Add(tile.Overrides.Progression - 1);
            }
        }

        var handled = 0;
        for (var index = 1; index < declarations.Count; index++)
        {
            var damaged = source.ToArray();
            damaged[declarations[index]] = CommentMarker;
            var samples = NewWorkspace(shape.Size);
            _ = Rejects(damaged, samples, token);
            handled++;
        }

        await Assert.That(handled).IsGreaterThan(0);
    }

    /// <summary>Reads progression volumes whose component indices occupy two bytes.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeComponents_WideComponentIndices_ReadsTwoByteVolumes(CancellationToken token)
    {
        const int Components = 257;
        const byte AllResolutions = 0x21;
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(new int[Components], new(1, 1), new(1, 1), Components, token);
        byte[] marker = [0xFF, 0x5F, 0, 0x0B, 0, 0, 0, 0, 0x01, AllResolutions, 0x01, 0x01, 0];
        var first = raw.AsSpan().IndexOf<byte>([0xFF, 0x90]);
        var output = new ArrayBufferWriter<byte>();
        output.Write(raw.AsSpan(0, first));
        output.Write(marker);
        output.Write(raw.AsSpan(first));
        var decoded = new int[Components];

        var information = Jpeg2000Decoder.DecodeComponents(output.WrittenSpan, decoded, token);

        await Assert.That(information.Components).IsEqualTo(Components);
    }

    /// <summary>Builds a patterned image with odd origins and edge tiles for precinct-order tests.</summary>
    /// <returns>The shared fixture geometry.</returns>
    private static Jpeg2000SubsampledInputOptions FixtureShape()
    {
        const int Width = 79;
        const int Height = 63;
        const int Tile = 41;
        const ushort Layers = 3;
        return new(new(Width, Height), new(Tile, Tile), 1, Layers, Jpeg2000Progression.LayerResolutionComponentPosition, true, true);
    }

    /// <summary>Builds volumes that revisit some group layers while leaving all other packets covered.</summary>
    /// <param name="order">The progression to exercise for the second volume.</param>
    /// <returns>The volume declarations in transmission order.</returns>
    private static Jpeg2000ProgressionVolumesVolume[] Volumes(Jpeg2000Progression order)
    {
        const int Two = 2;
        const int Three = 3;
        return
        [
            new(0, 1, 1, Three, 1, Jpeg2000Progression.ComponentPositionResolutionLayer),
            new(1, Three, 0, Two, Two, order),
            new(0, Three, 0, Three, Three, Jpeg2000Progression.PositionComponentResolutionLayer),
            new(0, Three, 0, Three, Two, Jpeg2000Progression.ComponentPositionResolutionLayer),
        ];
    }

    /// <summary>Appends one marker to the main header without changing any tile-part bytes.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="marker">The complete marker segment.</param>
    /// <param name="token">Cancels parsing the original header.</param>
    /// <returns>The codestream with the additional main marker.</returns>
    private static byte[] InsertMainMarker(ReadOnlySpan<byte> source, ReadOnlySpan<byte> marker, CancellationToken token)
    {
        var main = Jpeg2000Header.ReadMainHeader(source, Jpeg2000Header.ReadSize(source), validatedPrecision: true, token);
        var output = new ArrayBufferWriter<byte>();
        output.Write(source[..main.FirstTile]);
        output.Write(marker);
        output.Write(source[main.FirstTile..]);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Compares two differently ordered encodings of the same samples.</summary>
    /// <param name="source">The explicit progression encoding.</param>
    /// <param name="reference">The default progression encoding.</param>
    /// <param name="reduction">The number of finest resolutions to omit.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether both outputs have identical geometry and samples.</returns>
    private static bool Matches(ReadOnlySpan<byte> source, ReadOnlySpan<byte> reference, int reduction, CancellationToken token)
    {
        var actual = NewWorkspace(FixtureShape().Size);
        var expected = new int[actual.Length];
        var first = Jpeg2000Decoder.DecodePlanar(source, actual, reduction, token);
        var second = Jpeg2000Decoder.DecodePlanar(reference, expected, reduction, token);
        return first == second && actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Reserves enough native output storage for all component planes.</summary>
    /// <param name="size">The unreduced image size.</param>
    /// <returns>The destination sample buffer.</returns>
    private static int[] NewWorkspace(ImageSize size) => new int[size.Width * size.Height * Jpeg2000Header.ColorComponents];

    /// <summary>Checks for a format error without catching unexpected indexing or arithmetic errors.</summary>
    /// <param name="source">The malformed codestream.</param>
    /// <param name="samples">The native destination buffer.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether decoding diagnosed invalid input.</returns>
    private static bool Rejects(ReadOnlySpan<byte> source, Span<int> samples, CancellationToken token)
    {
        try
        {
            _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }
}
