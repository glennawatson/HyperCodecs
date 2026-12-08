// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures JPEG 2000 component and single-layer positioning without whole-image resampling.</summary>
public class Jpeg2000RegistrationBenchmarks
{
    /// <summary>The native width, including a vector tail.</summary>
    private const int Width = 1921;

    /// <summary>The number of native rows.</summary>
    private const int Height = 16;

    /// <summary>The registered two-to-one expansion ratio.</summary>
    private const int DoubleRate = 2;

    /// <summary>The CRG value representing three-quarters of one sample space.</summary>
    private const ushort ThreeQuarters = 0xC000;

    /// <summary>The destination row used for all layouts.</summary>
    private readonly byte[] _output = new byte[Width * DoubleRate];

    /// <summary>The component storage reused for metadata extraction and presentation.</summary>
    private readonly Jpeg2000ComponentRegistration[] _workspace = new Jpeg2000ComponentRegistration[1];

    /// <summary>The original gray planes.</summary>
    private readonly int[] _samples = new int[Width * Height];

    /// <summary>The gray component descriptor derived from SIZ.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes = new Jpeg2000ComponentPlane[1];

    /// <summary>The layout shared by the input codestreams.</summary>
    private Jpeg2000PlanarInformation _layout;

    /// <summary>The source with a CRG shift and no layer registration.</summary>
    private byte[] _shifted = [];

    /// <summary>The source with a two-to-one JPX layer expansion.</summary>
    private byte[] _expanded = [];

    /// <summary>The source with a fractional JPX layer downscale.</summary>
    private byte[] _reduced = [];

    /// <summary>Prepares standards-native inputs outside the measured region.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Factor = 37;
        const byte LayerDivisor = 3;
        var size = new ImageSize(Width, Height);
        _planes[0] = new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false));
        for (var index = 0; index < _samples.Length; index++)
        {
            _samples[index] = (index * Factor) & byte.MaxValue;
        }

        _shifted = Encode(size, new(ThreeQuarters, ThreeQuarters), null);
        _expanded = Encode(size, default, new(1, 1, DoubleRate, 1, 0, 0));
        _reduced = Encode(size, new(ThreeQuarters, 0), new(LayerDivisor, 1, DoubleRate, 1, 1, 0));
        _layout = Jpeg2000Decoder.GetPlanarInformation(_shifted, _planes, CancellationToken.None);
    }

    /// <summary>Reads CRG from an already identified codestream into caller-owned storage.</summary>
    /// <returns>Whether the codestream includes registration.</returns>
    [Benchmark]
    public bool ReadComponentRegistration() => Jpeg2000Decoder.GetFileMetadata(_shifted, CancellationToken.None).CopyComponentRegistrations(_workspace, CancellationToken.None);

    /// <summary>Writes shifted full-resolution rows with replicated edges.</summary>
    /// <returns>A sum of sampled output bytes.</returns>
    [Benchmark]
    public int CopyComponentShift() => Copy(_shifted);

    /// <summary>Writes the registered layer at twice the codestream width.</summary>
    /// <returns>A sum of sampled output bytes.</returns>
    [Benchmark]
    public int CopyDoubleWidthLayer() => Copy(_expanded);

    /// <summary>Aligns a shifted component to a fractional layer scale in one pass.</summary>
    /// <returns>A sum of sampled output bytes.</returns>
    [Benchmark]
    public int CopyFractionalLayer() => Copy(_reduced);

    /// <summary>Encodes the native values and selected marker combination for the benchmark.</summary>
    /// <param name="size">The size of the native plane.</param>
    /// <param name="component">The component offset.</param>
    /// <param name="layer">The JPX scale and translation, or null for a raw codestream.</param>
    /// <returns>The complete source bytes.</returns>
    private byte[] Encode(ImageSize size, Jpeg2000ComponentRegistration component, Jpeg2000LayerRegistration? layer)
    {
        var options = Jpeg2000EncodingOptions.Default with { ComponentRegistrations = new Jpeg2000ComponentRegistration[] { component } };
        var output = new ArrayBufferWriter<byte>();
        if (layer.HasValue)
        {
            var declaration = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default) { LayerRegistration = layer };
            Jpeg2000Encoder.EncodePlanarJpx(_samples, size, _planes, options, declaration, output, CancellationToken.None);
        }
        else
        {
            Jpeg2000Encoder.EncodePlanarCodestream(_samples, size, _planes, options, output, CancellationToken.None);
        }

        return output.WrittenSpan.ToArray();
    }

    /// <summary>Copies all registered rows using the same buffers.</summary>
    /// <param name="source">The selected metadata and codestream.</param>
    /// <returns>A sample-derived value.</returns>
    private int Copy(byte[] source)
    {
        var token = CancellationToken.None;
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        var rows = Jpeg2000SampleRows.Create(metadata, _layout, _planes, _samples, [], token).WithRegistration(0, _workspace, token);
        var sum = 0;
        for (var y = 0; y < rows.Size.Height; y++)
        {
            rows.CopyRow(y, [0], _output, token);
            sum += _output[y];
        }

        return sum;
    }
}
