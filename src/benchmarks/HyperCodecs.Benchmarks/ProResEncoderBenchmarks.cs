// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures ProRes writing for DC-only and fully textured ten-bit 4:2:2 input.</summary>
public class ProResEncoderBenchmarks
{
    /// <summary>A small width and height that require coded edge padding.</summary>
    private const int SmallEdge = 15;

    /// <summary>A moderate size containing full slices and a partial slice.</summary>
    private const int MediumEdge = 257;

    /// <summary>A large size representative of a camera frame.</summary>
    private const int LargeEdge = 1_080;

    /// <summary>The nominal BT.709 black luma value at ten bits.</summary>
    private const ushort Black = 64;

    /// <summary>The ten-bit midpoint for both chroma planes.</summary>
    private const ushort Neutral = 512;

    /// <summary>The number of unsigned ten-bit levels.</summary>
    private const int SampleValues = 1_024;

    /// <summary>A quantization index usable for both detailed and simple footage.</summary>
    private const int QuantizationIndex = 8;

    /// <summary>The deterministic source sample seed.</summary>
    private const int SampleSeed = 0x69637066;

    /// <summary>The caller's warmed coded frame buffer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The frame dimensions and quantization selection.</summary>
    private ProResEncodingOptions _options;

    /// <summary>The active luma input for the requested pattern.</summary>
    private ushort[] _luma = [];

    /// <summary>The active Cb input for the requested pattern.</summary>
    private ushort[] _chromaBlue = [];

    /// <summary>The active Cr input for the requested pattern.</summary>
    private ushort[] _chromaRed = [];

    /// <summary>Gets or sets the width and height in samples.</summary>
    [Params(SmallEdge, MediumEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Gets or sets a value indicating whether the input contains spatial detail.</summary>
    [Params(false, true)]
    public bool Textured { get; set; }

    /// <summary>Creates the input and reserves the output capacity outside the measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var chromaWidth = (Edge + 1) >> 1;
        _options = new(Edge, Edge, QuantizationIndex);
        _luma = new ushort[Edge * Edge];
        _chromaBlue = new ushort[chromaWidth * Edge];
        _chromaRed = new ushort[_chromaBlue.Length];
        if (Textured)
        {
            var random = new SeededRandom(SampleSeed);
            Populate(_luma, random);
            Populate(_chromaBlue, random);
            Populate(_chromaRed, random);
        }
        else
        {
            _luma.AsSpan().Fill(Black);
            _chromaBlue.AsSpan().Fill(Neutral);
            _chromaRed.AsSpan().Fill(Neutral);
        }

        _ = Encode();
    }

    /// <summary>Encodes one ten-bit 4:2:2 frame to a reused caller buffer.</summary>
    /// <returns>The coded frame length in bytes.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        ProResEncoder.Encode(_luma, _chromaBlue, _chromaRed, _options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Fills a plane with deterministic unsigned ten-bit values.</summary>
    /// <param name="samples">The plane to fill.</param>
    /// <param name="random">The deterministic sample source.</param>
    private static void Populate(Span<ushort> samples, SeededRandom random)
    {
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (ushort)random.Next(SampleValues);
        }
    }
}
