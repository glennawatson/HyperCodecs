// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Matroska;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures multiplexing separately from frame compression with a reused output buffer.</summary>
public class MatroskaVideoEncoderBenchmarks
{
    /// <summary>The number of frames in each document.</summary>
    private const int FrameCount = 48;

    /// <summary>The duration of a frame in milliseconds.</summary>
    private const int FrameMilliseconds = 40;

    /// <summary>The coded width used in the track metadata.</summary>
    private const int Width = 1_280;

    /// <summary>The coded height used in the track metadata.</summary>
    private const int Height = 720;

    /// <summary>The bytes in the small-packet case.</summary>
    private const int ShortPacketBytes = 120;

    /// <summary>The bytes in a medium packet.</summary>
    private const int MediumPacketBytes = 8 * 1_024;

    /// <summary>The bytes in a packet large enough to split output spans and Clusters.</summary>
    private const int LargePacketBytes = 512 * 1_024;

    /// <summary>Extra capacity for metadata and framing.</summary>
    private const int ContainerOverhead = 4 * 1_024;

    /// <summary>The video track for the benchmark.</summary>
    private readonly MatroskaVideoTrack _track = new(MatroskaVideoCodec.Vp8, Width, Height, default, TimeSpan.FromMilliseconds(FrameMilliseconds));

    /// <summary>The packet buffers are prepared outside the measured call.</summary>
    private MatroskaVideoFrame[] _frames = [];

    /// <summary>The reused output buffer.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>Gets or sets the bytes copied for each frame.</summary>
    [Params(ShortPacketBytes, MediumPacketBytes, LargePacketBytes)]
    public int PacketBytes { get; set; }

    /// <summary>Prepares packet-sized buffers and reserves the complete output capacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _output = new((PacketBytes * FrameCount) + ContainerOverhead);
        _frames = new MatroskaVideoFrame[FrameCount];
        var data = new byte[PacketBytes];
        for (var index = 0; index < _frames.Length; index++)
        {
            _frames[index] = new(data, TimeSpan.FromMilliseconds(index * FrameMilliseconds), index == 0);
        }
    }

    /// <summary>Writes the complete one-track container from prepared packets.</summary>
    /// <returns>The output byte count.</returns>
    [Benchmark]
    public int Multiplex()
    {
        _output.ResetWrittenCount();
        MatroskaVideoEncoder.Encode(_track, _frames, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
