// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures direct packed input, container metadata and native component decoding.</summary>
public class Jpeg2000FileEncoderBenchmarks
{
    /// <summary>The reference width with a clipped right tile.</summary>
    private const int Width = 129;

    /// <summary>The reference height with a clipped bottom tile.</summary>
    private const int Height = 91;

    /// <summary>The number of RGBA or CMYK samples per pixel.</summary>
    private const int Channels = 4;

    /// <summary>The total number of packed samples.</summary>
    private const int SampleCount = Width * Height * Channels;

    /// <summary>The reusable native decode destination.</summary>
    private readonly int[] _decoded = new int[SampleCount];

    /// <summary>The writer reused across encode iterations.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The shared interleaved source layout.</summary>
    private Jpeg2000PackedLayout _layout;

    /// <summary>The big-endian packed source bytes.</summary>
    private byte[] _samples = [];

    /// <summary>The fixed file used by the decoder benchmark.</summary>
    private ReadOnlyMemory<byte> _encoded;

    /// <summary>The grading and channel declaration.</summary>
    private Jpeg2000FileOptions _file;

    /// <summary>The quality and partition configuration of both workloads.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>Gets or sets whether this case writes JPX CMYK instead of JP2 RGB with ICC and opacity.</summary>
    [Params(false, true)]
    public bool JpxCyanMagentaYellowBlack { get; set; }

    /// <summary>Gets or sets the native sample precision of the packed raster.</summary>
    [Params(Jpeg2000SamplePrecision.WordBits, Jpeg2000SamplePrecision.MaximumNativeBits)]
    public int BitDepth { get; set; }

    /// <summary>Builds a deterministic detailed native image and warms all working buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Levels = 2;
        const int TileSide = 65;
        const int Seed = 530;
        _layout = new(new(Width, Height), Channels, BitDepth);
        _samples = new byte[SampleCount * Jpeg2000PackedSamples.SampleBytes(BitDepth)];
        new SeededRandom(Seed).NextBytes(_samples);
        _options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = Levels, TileSize = new(TileSide, TileSide) };
        _file = JpxCyanMagentaYellowBlack ? new(Jpeg2000ColorSpace.CyanMagentaYellowBlack, default, default) : new(default, Jpeg2000AlphaAssociation.Straight, BuildProfile());
        _ = EncodePacked();
        _encoded = _destination.WrittenMemory.ToArray();
        _ = DecodeNative();
    }

    /// <summary>Writes the selected complete file directly from the packed byte source.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodePacked()
    {
        _destination.ResetWrittenCount();
        if (JpxCyanMagentaYellowBlack)
        {
            Jpeg2000Encoder.EncodePackedJpx(_samples, _layout, _options, _file, _destination, CancellationToken.None);
        }
        else
        {
            Jpeg2000Encoder.EncodePackedJp2(_samples, _layout, _options, _file, _destination, CancellationToken.None);
        }

        return _destination.WrittenCount;
    }

    /// <summary>Decodes the file into caller-owned integer planes.</summary>
    /// <returns>The number of native samples written.</returns>
    [Benchmark]
    public int DecodeNative() => Jpeg2000Decoder.DecodePlanar(_encoded.Span, _decoded, CancellationToken.None).SampleCount;

    /// <summary>Builds an original restricted matrix test profile.</summary>
    /// <returns>The profile bytes to place in the wrapped file.</returns>
    private static ReadOnlyMemory<byte> BuildProfile()
    {
        const double Half = 0.5;
        const double Quarter = 0.25;
        var profile = new IccRedGreenBlueDisplayProfile(
            "JP2 benchmark profile",
            "CC0",
            DateTimeOffset.UnixEpoch,
            new(1, 1, 1),
            new(new(Half, Quarter, 0), default),
            new(new(Quarter, Half, Quarter), default),
            new(new(Quarter, Quarter, Half), default));
        var writer = new ArrayBufferWriter<byte>();
        IccProfileEncoder.Encode(profile, writer, CancellationToken.None);
        return writer.WrittenMemory;
    }
}
