// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures stable FFV1 frame and Configuration Record writing into reused memory.</summary>
public class Ffv1EncoderBenchmarks
{
    /// <summary>A short row that uses scalar prediction.</summary>
    private const int TinyEdge = 9;

    /// <summary>An odd dimension that needs four independent slices.</summary>
    private const int MediumEdge = 353;

    /// <summary>A dimension large enough to require more than four slices.</summary>
    private const int LargeEdge = 1080;

    /// <summary>The seed for high-entropy source data.</summary>
    private const int Seed = 0x46465631;

    /// <summary>Receives encoded bytes for both workloads.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The frame format for the current workload.</summary>
    private Ffv1Format _format;

    /// <summary>The luma plane with predictable sample differences.</summary>
    private byte[] _image = [];

    /// <summary>The high-entropy luma plane used to stress the range coder.</summary>
    private byte[] _noise = [];

    /// <summary>Gets or sets the common width and height of the frame.</summary>
    [Params(TinyEdge, MediumEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Initializes constant inputs and reserves capacity before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _format = new(Edge, Edge, Ffv1PixelFormat.Gray8);
        _image = new byte[Edge * Edge];
        _noise = new byte[_image.Length];
        for (var row = 0; row < Edge; row++)
        {
            for (var column = 0; column < Edge; column++)
            {
                _image[(row * Edge) + column] = (byte)(row + column);
            }
        }

        new SeededRandom(Seed).NextBytes(_noise);
        Ffv1Encoder.Encode(_format, _noise, _output, CancellationToken.None);
        _output.ResetWrittenCount();
        Ffv1Encoder.Encode(_format, _image, _output, CancellationToken.None);
    }

    /// <summary>Writes a frame with predictable spatial changes and regular byte wrapping.</summary>
    /// <returns>The number of coded bytes.</returns>
    [Benchmark]
    public int EncodeGradient()
    {
        _output.ResetWrittenCount();
        Ffv1Encoder.Encode(_format, _image, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes a frame with unpredictable sample differences.</summary>
    /// <returns>The number of coded bytes.</returns>
    [Benchmark]
    public int EncodeNoise()
    {
        _output.ResetWrittenCount();
        Ffv1Encoder.Encode(_format, _noise, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes the separate Configuration Record for the selected frame dimensions.</summary>
    /// <returns>The number of coded bytes.</returns>
    [Benchmark]
    public int WriteConfiguration()
    {
        _output.ResetWrittenCount();
        Ffv1Encoder.WriteConfiguration(_format, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
