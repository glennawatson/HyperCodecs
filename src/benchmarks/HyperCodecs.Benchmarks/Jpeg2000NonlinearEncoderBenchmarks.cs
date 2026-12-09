// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures encoding already transformed samples with main and tile Annex K markers.</summary>
public class Jpeg2000NonlinearEncoderBenchmarks
{
    /// <summary>The native descriptor of the independent grayscale image.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes = new Jpeg2000ComponentPlane[1];

    /// <summary>The reusable file writer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The source geometry.</summary>
    private ImageSize _size;

    /// <summary>The native samples in the coded range.</summary>
    private int[] _samples = [];

    /// <summary>The tile layout and reverse point transforms.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>Loads an independent native image and prepares an eight-bit gamma with a tile override.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int TileSide = 32;
        var source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jpeg2000.j2k"));
        var information = Jpeg2000Decoder.GetPlanarInformation(source, _planes, CancellationToken.None);
        _size = information.Size;
        _samples = new int[information.SampleCount];
        _ = Jpeg2000Decoder.DecodePlanar(source, _samples, CancellationToken.None);
        _options = Jpeg2000EncodingOptions.Default with
        {
            TileSize = new(TileSide, TileSide),
            NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(-1, Jpeg2000NonlinearInput.SquareRoot.ToArray()), new(1, Jpeg2000NonlinearInput.Wide.ToArray()) },
        };
        _ = EncodeJpx();
    }

    /// <summary>Encodes the native plane with main and tile transforms in a raw codestream.</summary>
    /// <returns>The codestream length.</returns>
    [Benchmark]
    public int EncodeCodestream()
    {
        _output.ResetWrittenCount();
        Jpeg2000Encoder.EncodePlanarCodestream(_samples, _size, _planes, _options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes the native plane with JPX metadata for the post-transform range.</summary>
    /// <returns>The file length.</returns>
    [Benchmark]
    public int EncodeJpx()
    {
        _output.ResetWrittenCount();
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default);
        Jpeg2000Encoder.EncodePlanarJpx(_samples, _size, _planes, _options, file, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
