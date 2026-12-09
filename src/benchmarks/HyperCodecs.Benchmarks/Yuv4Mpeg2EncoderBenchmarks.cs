// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures stream metadata and plane copying with reused YUV4MPEG2 buffers.</summary>
public class Yuv4Mpeg2EncoderBenchmarks
{
    /// <summary>A frame small enough for the header to matter.</summary>
    private const int Small = 16;

    /// <summary>A frame whose luma exactly fills one write chunk.</summary>
    private const int SingleChunk = 256;

    /// <summary>A frame with all planes larger than one write chunk.</summary>
    private const int MultipleChunks = 1_024;

    /// <summary>The capacity reserved for stream and frame headers.</summary>
    private const int HeaderCapacity = 256;

    /// <summary>The random seed for sample bytes.</summary>
    private const int SampleSeed = 0x59344D;

    /// <summary>The number of luma samples per chroma sample in 4:2:0.</summary>
    private const int LumaToChroma = 4;

    /// <summary>The exact frame rate numerator.</summary>
    private const int FrameRateNumerator = 30_000;

    /// <summary>The exact frame rate denominator.</summary>
    private const int FrameRateDenominator = 1_001;

    /// <summary>The input luma plane.</summary>
    private byte[] _y = [];

    /// <summary>The input blue-difference chroma plane.</summary>
    private byte[] _chromaBlue = [];

    /// <summary>The input red-difference chroma plane.</summary>
    private byte[] _chromaRed = [];

    /// <summary>The format of the benchmark stream.</summary>
    private Yuv4Mpeg2Format _format;

    /// <summary>The buffer reserved for in-memory output.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>Gets or sets the width and height of the square frame.</summary>
    [Params(Small, SingleChunk, MultipleChunks)]
    public int Edge { get; set; }

    /// <summary>Creates input and reserves the output so the writer does not grow during measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _format = new(Edge, Edge, Yuv4Mpeg2Chroma.Yuv420Mpeg2, Yuv4Mpeg2Interlace.Progressive, new(FrameRateNumerator, FrameRateDenominator), new(1, 1));
        _y = new byte[Edge * Edge];
        _chromaBlue = new byte[_y.Length / LumaToChroma];
        _chromaRed = new byte[_chromaBlue.Length];
        var random = new SeededRandom(SampleSeed);
        random.NextBytes(_y);
        random.NextBytes(_chromaBlue);
        random.NextBytes(_chromaRed);
        _output = new(HeaderCapacity + _y.Length + _chromaBlue.Length + _chromaRed.Length);
    }

    /// <summary>Writes a stream header, one frame marker and the 4:2:0 planes.</summary>
    /// <returns>The complete stream length in bytes.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        Yuv4Mpeg2Encoder.Encode(_format, new(_y, _chromaBlue, _chromaRed), _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes just the stream metadata.</summary>
    /// <returns>The stream header length in bytes.</returns>
    [Benchmark]
    public int WriteHeader()
    {
        _output.ResetWrittenCount();
        Yuv4Mpeg2Encoder.WriteHeader(_format, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes a frame marker and its 4:2:0 planes with no stream metadata.</summary>
    /// <returns>The frame record length in bytes.</returns>
    [Benchmark]
    public int WriteFrame()
    {
        _output.ResetWrittenCount();
        Yuv4Mpeg2Encoder.WriteFrame(_format, new(_y, _chromaBlue, _chromaRed), _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
