// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Video.Avi;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures indexed, uncompressed AVI writing with a warmed output buffer.</summary>
public class AviEncoderBenchmarks
{
    /// <summary>The horizontal part of the benchmark aspect ratio.</summary>
    private const int AspectWidth = 16;

    /// <summary>The vertical part of the benchmark aspect ratio.</summary>
    private const int AspectHeight = 9;

    /// <summary>The number of frames written in each operation.</summary>
    private const int FrameCount = 4;

    /// <summary>The fixed frames per second.</summary>
    private const uint FrameRate = 30;

    /// <summary>The smallest benchmark frame width.</summary>
    private const int PreviewWidth = 320;

    /// <summary>The high definition benchmark frame width.</summary>
    private const int HighDefinitionWidth = 1280;

    /// <summary>The full high definition benchmark frame width.</summary>
    private const int FullHighDefinitionWidth = 1920;

    /// <summary>The space needed for the container headers and index.</summary>
    private const int ContainerAllowance = 512;

    /// <summary>The reusable AVI output buffer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The packed source frames.</summary>
    private ReadOnlyMemory<byte>[] _frames = [];

    /// <summary>The shared source frame dimensions.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the frame width in pixels.</summary>
    [Params(PreviewWidth, HighDefinitionWidth, FullHighDefinitionWidth)]
    public int Width { get; set; }

    /// <summary>Allocates the frame buffers and reserves the full encoded size.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, (Width * AspectHeight) / AspectWidth);
        _frames = new ReadOnlyMemory<byte>[FrameCount];
        for (var frame = 0; frame < _frames.Length; frame++)
        {
            _frames[frame] = new byte[_size.RedGreenBlueAlphaByteCount];
        }

        _ = _output.GetSpan((_size.RedGreenBlueAlphaByteCount * FrameCount) + ContainerAllowance);
    }

    /// <summary>Writes a complete four-frame AVI with its seek index.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        AviEncoder.Encode(_frames, _size, new(FrameRate, 1), _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
