// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures JPEG 2000 decoding with a caller-owned pixel buffer.</summary>
public class HyperCodecsJpeg2000Benchmarks
{
    /// <summary>The encoded grayscale image in the JP2 container.</summary>
    private const string Jp2 = "image-jpeg2000.jp2";

    /// <summary>The encoded grayscale image as a raw codestream.</summary>
    private const string J2k = "image-jpeg2000.j2k";

    /// <summary>The RGB JP2 file with two reversible decompositions.</summary>
    private const string Color = "image-jpeg2000-color.jp2";

    /// <summary>A sparse multi-block tile generated from the released codestream.</summary>
    private const string MultiBlock = "MultiBlock";

    /// <summary>A scalar-quantized block generated from the released grayscale codestream.</summary>
    private const string Irreversible = "Irreversible";

    /// <summary>A grid of offset wavelet tiles in reverse order.</summary>
    private const string WaveletTiles = "WaveletTiles";

    /// <summary>A clipped grid of rectangular precincts using RLCP order.</summary>
    private const string PrecinctGrid = "PrecinctGrid";

    /// <summary>An empty grid at the smallest precinct size.</summary>
    private const string EmptyPrecinctGrid = "EmptyPrecinctGrid";

    /// <summary>An empty single-sample precinct grid with SOP and EPH on every packet.</summary>
    private const string EmptyMarkedGrid = "EmptyMarkedGrid";

    /// <summary>A clipped rectangular precinct grid in RPCL order with packet delimiters.</summary>
    private const string MarkedResolutionPositionComponentLayer = "MarkedRpcl";

    /// <summary>A clipped rectangular precinct grid in PCRL order with packet delimiters.</summary>
    private const string MarkedPositionComponentResolutionLayer = "MarkedPcrl";

    /// <summary>A clipped rectangular precinct grid in CPRL order with packet delimiters.</summary>
    private const string MarkedComponentPositionResolutionLayer = "MarkedCprl";

    /// <summary>The encoded input, loaded once.</summary>
    private byte[] _source = [];

    /// <summary>The packed RGBA output, reused between iterations.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the source file name.</summary>
    [Params(
        Jp2,
        J2k,
        Color,
        MultiBlock,
        Irreversible,
        WaveletTiles,
        PrecinctGrid,
        EmptyPrecinctGrid,
        EmptyMarkedGrid,
        MarkedResolutionPositionComponentLayer,
        MarkedPositionComponentResolutionLayer,
        MarkedComponentPositionResolutionLayer)]
    public string SourceFile { get; set; } = Jp2;

    /// <summary>Loads the encoded input and allocates the output buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixture = SourceFile is Jp2 or Color ? SourceFile : J2k;
        var data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        _source = SelectInput(data, SourceFile);
        _pixels = new byte[ImageDecoders.GetSize(_source, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes through the public entry point.</summary>
    /// <returns>The dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeImage() => ImageDecoders.Decode(_source, _pixels, CancellationToken.None);

    /// <summary>Selects the stored fixture or builds the requested synthetic packet layout.</summary>
    /// <param name="data">The original released fixture.</param>
    /// <param name="name">The benchmark input label.</param>
    /// <returns>The encoded input.</returns>
    private static byte[] SelectInput(byte[] data, string name)
    {
        const int Columns = 9;
        const int Rows = 5;
        const int TileGrid = 2;
        const byte Expounded = 2;
        return name switch
        {
            MultiBlock => Jpeg2000MultiBlockInput.Build(data, new(Columns, Rows), CancellationToken.None).Data,
            Irreversible => Jpeg2000IrreversibleInput.Build(data, Expounded, CancellationToken.None),
            WaveletTiles => Jpeg2000TileInput.Build(data, new(TileGrid, TileGrid), wavelet: true, empty: false, CancellationToken.None).Data,
            PrecinctGrid => Jpeg2000PrecinctInput.Build(data, defaultSizes: false, resolutionFirst: true, CancellationToken.None).Data,
            EmptyPrecinctGrid => Jpeg2000PrecinctInput.BuildEmpty(data, CancellationToken.None),
            EmptyMarkedGrid => Jpeg2000PacketMarkerInput.BuildEmpty(data, CancellationToken.None),
            MarkedResolutionPositionComponentLayer => MarkedPrecincts(data, Jpeg2000Progression.ResolutionPositionComponentLayer),
            MarkedPositionComponentResolutionLayer => MarkedPrecincts(data, Jpeg2000Progression.PositionComponentResolutionLayer),
            MarkedComponentPositionResolutionLayer => MarkedPrecincts(data, Jpeg2000Progression.ComponentPositionResolutionLayer),
            _ => data,
        };
    }

    /// <summary>Builds a marked four-precinct input in the requested position order.</summary>
    /// <param name="data">The original released fixture.</param>
    /// <param name="progression">The position-based packet order.</param>
    /// <returns>The encoded input.</returns>
    private static byte[] MarkedPrecincts(byte[] data, Jpeg2000Progression progression) =>
        Jpeg2000PacketMarkerInput.Build(data, progression, Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader, omitFirst: true, CancellationToken.None).Data;
}
