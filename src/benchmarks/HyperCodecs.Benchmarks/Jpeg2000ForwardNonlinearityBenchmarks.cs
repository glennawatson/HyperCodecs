// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures point conversion and JPX encoding of an original grayscale plane.</summary>
public class Jpeg2000ForwardNonlinearityBenchmarks
{
    /// <summary>The descriptor of the independent grayscale input.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes = new Jpeg2000ComponentPlane[1];

    /// <summary>The reusable file buffer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The source dimensions.</summary>
    private ImageSize _size;

    /// <summary>The original native samples.</summary>
    private int[] _samples = [];

    /// <summary>The coded precision and nonlinear curve.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>Gets or sets whether to use the non-monotone lookup table instead of gamma.</summary>
    [Params(false, true)]
    public bool Lookup { get; set; }

    /// <summary>Loads the test image and configures forward conversion at byte precision.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int TileSide = 32;
        var source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jpeg2000.j2k"));
        var information = Jpeg2000Decoder.GetPlanarInformation(source, _planes, CancellationToken.None);
        _size = information.Size;
        _samples = new int[information.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(source, _samples, CancellationToken.None);
        var parameters = Lookup ? Jpeg2000NonlinearInput.Triangle : Jpeg2000NonlinearInput.SquareRoot;
        var precision = _planes[0].Precision;
        _options = Jpeg2000EncodingOptions.Default with
        {
            TileSize = new(TileSide, TileSide),
            NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(-1, parameters.ToArray()) },
            NonlinearCodedPrecisions = new Jpeg2000SamplePrecision[] { precision },
        };
        _ = EncodeJpx();
    }

    /// <summary>Converts each tile to the coded range and writes the JPX file.</summary>
    /// <returns>The encoded file length.</returns>
    [Benchmark]
    public int EncodeJpx()
    {
        _output.ResetWrittenCount();
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default);
        Jpeg2000Encoder.EncodePlanarJpx(_samples, _size, _planes, _options, file, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
