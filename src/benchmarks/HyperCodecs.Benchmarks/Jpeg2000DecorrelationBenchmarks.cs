// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Annex J irreversible array decorrelation with caller-owned buffers.</summary>
public class Jpeg2000DecorrelationBenchmarks
{
    /// <summary>The image width and height.</summary>
    private const int Side = 256;

    /// <summary>The tile side when tiling is selected.</summary>
    private const int TileSide = 64;

    /// <summary>The number of coded and reconstructed components.</summary>
    private const int Components = 3;

    /// <summary>The MCT marker code.</summary>
    private const ushort ArrayMarker = 0xFF74;

    /// <summary>The MCC marker code.</summary>
    private const ushort CollectionMarker = 0xFF75;

    /// <summary>The CBD descriptor for unsigned 8-bit samples.</summary>
    private const byte UnsignedByte = 0x07;

    /// <summary>Reusable reconstructed component descriptors.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes = new Jpeg2000ComponentPlane[Components];

    /// <summary>The transformed codestream.</summary>
    private byte[] _encoded = [];

    /// <summary>The coded components as a Part 1 codestream.</summary>
    private byte[] _raw = [];

    /// <summary>The reusable native sample destination.</summary>
    private int[] _samples = [];

    /// <summary>Gets or sets whether the image is split into 64-by-64 tiles.</summary>
    [Params(false, true)]
    public bool Tiled { get; set; }

    /// <summary>Encodes three smooth coded planes and adds a YCbCr-to-RGB style matrix with offsets.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Area = Side * Side;
        const double RedChromaRed = 1.402;
        const double GreenChromaBlue = -0.344136;
        const double GreenChromaRed = -0.714136;
        const double BlueChromaBlue = 1.772;
        const double Offset = 128;
        const byte MatrixKind = 1;
        const byte OffsetKind = 2;
        const int Chroma = 2;
        var coded = new int[Area * Components];
        for (var pixel = 0; pixel < Area; pixel++)
        {
            var x = pixel % Side;
            var y = pixel / Side;
            coded[pixel] = (sbyte)((x + y) >> 2);
            coded[Area + pixel] = (sbyte)((x - y) >> 3);
            coded[(Chroma * Area) + pixel] = (sbyte)((x * y) >> 10);
        }

        var size = new ImageSize(Side, Side);
        var tile = Tiled ? new ImageSize(TileSide, TileSide) : size;
        const int Levels = 5;
        var options = Jpeg2000EncodingOptions.Default with { TileSize = tile, DecompositionLevels = Levels };
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(coded, size, Components, options, CancellationToken.None);
        _raw = raw;
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(markers, Components, UnsignedByte);
        Jpeg2000DecorrelationInput.Write(
            markers,
            ArrayMarker,
            Jpeg2000DecorrelationInput.WriteDoubleArray(MatrixKind, MatrixKind, [1, 0, RedChromaRed, 1, GreenChromaBlue, GreenChromaRed, 1, BlueChromaBlue, 0]));
        Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, Jpeg2000DecorrelationInput.WriteDoubleArray(OffsetKind, OffsetKind, [Offset, Offset, Offset]));
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, [0, 0, 0, 0, 0, .. Jpeg2000DecorrelationInput.SquareCollection]);
        _encoded = Jpeg2000DecorrelationInput.AddMain(raw, markers.WrittenSpan, false);
        var layout = Jpeg2000Decoder.GetPlanarInformation(_encoded, _planes, CancellationToken.None);
        _samples = new int[layout.SampleCount];
    }

    /// <summary>Decodes the same packets as a Part 1 codestream, without the matrix, through the 32-bit path.</summary>
    /// <returns>The coded layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodeCodedPlanes() => Jpeg2000Decoder.DecodePlanar(_raw, _samples, CancellationToken.None);

    /// <summary>Reads the reconstructed layout from CBD without decoding packets.</summary>
    /// <returns>The reconstructed layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation ReadLayout() => Jpeg2000Decoder.GetPlanarInformation(_encoded, _planes, CancellationToken.None);

    /// <summary>Reconstructs the coded planes and applies the matrix and offsets.</summary>
    /// <returns>The reconstructed layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodePlanes() => Jpeg2000Decoder.DecodePlanar(_encoded, _samples, CancellationToken.None);
}
