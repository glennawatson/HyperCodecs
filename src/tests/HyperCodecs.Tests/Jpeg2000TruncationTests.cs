// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Decodes every physical truncation of multi-tile, multi-layer codestreams in compatible mode.</summary>
public sealed class Jpeg2000TruncationTests
{
    /// <summary>The side of the test image.</summary>
    private const int Side = 32;

    /// <summary>The side of one tile.</summary>
    private const int TileSide = 16;

    /// <summary>The number of quality layers.</summary>
    private const int Layers = 3;

    /// <summary>The side of the small precincts that create many packet addresses.</summary>
    private const int PrecinctSide = 16;

    /// <summary>The number of decomposition levels.</summary>
    private const int Levels = 2;

    /// <summary>The number of resolution levels that receive an explicit precinct size.</summary>
    private const int Resolutions = Levels + 1;

    /// <summary>The multiplier that fills the test image with a varied pattern.</summary>
    private const int PatternStep = 37;

    /// <summary>Recovers the complete packets of a stream cut at any byte, or rejects it with a data error.</summary>
    /// <param name="progression">The packet progression order.</param>
    /// <param name="markers">The packet delimiters.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000Progression.LayerResolutionComponentPosition, Jpeg2000PacketMarkers.None)]
    [Arguments(Jpeg2000Progression.ResolutionLayerComponentPosition, Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader)]
    [Arguments(Jpeg2000Progression.PositionComponentResolutionLayer, Jpeg2000PacketMarkers.EndHeader)]
    public async Task DecodePlanarRows_AnyCut_RecoversOrThrowsDataError(Jpeg2000Progression progression, Jpeg2000PacketMarkers markers, CancellationToken token)
    {
        var codestream = Encode(progression, markers, token);
        var unexpected = 0;
        var recovered = 0;
        var target = new int[Side * Side];
        Jpeg2000PlanarRowHandler<int[]> copy = static (scoped Jpeg2000PlanarRow row, scoped ref int[] result, CancellationToken _) =>
            row.Samples.CopyTo(result.AsSpan(((int)row.Row * Side) + (int)row.Plane.Left, row.Samples.Length));
        for (var length = 1; length < codestream.Length; length++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                _ = Jpeg2000Decoder.DecodePlanarRows(codestream.AsSpan(0, length), 0, 1, Jpeg2000PdfReadMode.Compatible, copy, ref target, token);
                recovered++;
            }
            catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException or NotSupportedException)
            {
                continue;
            }
            catch (Exception)
            {
                unexpected++;
            }
        }

        await Assert.That(unexpected).IsEqualTo(0);
        await Assert.That(recovered).IsGreaterThan(0);
    }

    /// <summary>Recovers or rejects progression-change streams cut at any byte.</summary>
    /// <param name="tileMarkers">Whether the progression volumes are declared in the tile-part headers.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodePlanarRows_AnyCutOfAProgressionChangeStream_RecoversOrThrowsDataError(bool tileMarkers, CancellationToken token)
    {
        const int Width = 21;
        const int Height = 17;
        const int TileWidth = 11;
        const int TileHeight = 9;
        const ushort ChangeLayers = 3;
        const int Spacing = 2;
        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(TileWidth, TileHeight), 1, ChangeLayers, Jpeg2000Progression.LayerResolutionComponentPosition, false, true);
        Jpeg2000ProgressionVolumesVolume[] volumes =
        [
            new(0, 1, 1, ChangeLayers, 1, Jpeg2000Progression.ComponentPositionResolutionLayer),
            new(0, ChangeLayers, 0, ChangeLayers, ChangeLayers, Jpeg2000Progression.ResolutionLayerComponentPosition),
        ];
        var codestream = Jpeg2000SubsampledInput.Build(shape, [new(1, 1), new(Spacing, 1), new(1, Spacing)], null, new(volumes, tileMarkers), token);

        await Assert.That(CountUnexpectedFailures(codestream, token)).IsEqualTo(0);
    }

    /// <summary>Decodes every prefix of a stream in compatible mode and counts failures other than data errors.</summary>
    /// <param name="codestream">The complete codestream.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The number of prefixes that failed with an unexpected exception.</returns>
    private static int CountUnexpectedFailures(byte[] codestream, CancellationToken token)
    {
        var unexpected = 0;
        var consumed = 0;
        Jpeg2000PlanarRowHandler<int> count = static (scoped Jpeg2000PlanarRow row, scoped ref int state, CancellationToken _) => state += row.Samples.Length;
        for (var length = 1; length < codestream.Length; length++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                _ = Jpeg2000Decoder.DecodePlanarRows(codestream.AsSpan(0, length), 0, 1, Jpeg2000PdfReadMode.Compatible, count, ref consumed, token);
            }
            catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException or NotSupportedException)
            {
                continue;
            }
            catch (Exception)
            {
                unexpected++;
            }
        }

        return unexpected;
    }

    /// <summary>Encodes a patterned gray image as several tiles, layers and precincts.</summary>
    /// <param name="progression">The packet progression order.</param>
    /// <param name="markers">The packet delimiters.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Encode(Jpeg2000Progression progression, Jpeg2000PacketMarkers markers, CancellationToken token)
    {
        var pixels = new byte[Side * Side];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)(index * PatternStep);
        }

        var sizes = new ImageSize[Resolutions];
        sizes.AsSpan().Fill(new(PrecinctSide, PrecinctSide));
        var options = Jpeg2000EncodingOptions.Default with
        {
            TileSize = new(TileSide, TileSide),
            DecompositionLevels = Levels,
            QualityLayers = Layers,
            Progression = progression,
            PacketMarkers = markers,
            ResolutionPrecinctSizes = sizes,
        };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(pixels, new(new(Side, Side), 1, Jpeg2000SamplePrecision.ByteBits), options, writer, token);
        return writer.WrittenSpan.ToArray();
    }
}
