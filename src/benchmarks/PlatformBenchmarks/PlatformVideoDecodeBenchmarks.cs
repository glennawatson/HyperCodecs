// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Platform.Video;

namespace HyperCodecs.Benchmarks;

/// <summary>
/// Decodes the same files with the C# decoder and with the system's decoder (whatever the picture size), keeping the decoder from run to run so the cost
/// of starting it is not counted.
/// </summary>
public class PlatformVideoDecodeBenchmarks
{
    /// <summary>The coded pictures, read once.</summary>
    private readonly List<MediaPacket> _packets = [];

    /// <summary>The decoded pictures, cleared as they are handed back.</summary>
    private readonly List<VideoFrame> _frames = [];

    /// <summary>The decoder under test, kept between runs.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Gets or sets the file under test.</summary>
    [Params("h264-b-cabac-deblock.mp4", "h265-b.mp4")]
    public string Source { get; set; } = "h264-b-cabac-deblock.mp4";

    /// <summary>Gets or sets a value indicating whether to use the system's decoder instead of the C# one.</summary>
    [Params(false, true)]
    public bool System { get; set; }

    /// <summary>Reads the coded pictures of the file and makes the decoder.</summary>
    /// <exception cref="NotSupportedException">No decoder handles the track.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _packets.Clear();
        var track = VideoDecodeRuns.Read(Source, _packets);
        _decoder = (System ? PlatformVideoDecoders.TryCreate(track, out _) : VideoDecoders.Create(track)) ?? throw new NotSupportedException("No decoder for the track.");
    }

    /// <summary>Lets go of the decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Decodes every picture.</summary>
    /// <returns>The number of pictures.</returns>
    [Benchmark]
    public int DecodeAll() => VideoDecodeRuns.DecodeAll(Required.Value(_decoder), _packets, _frames);
}
