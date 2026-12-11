// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Opens, reads and seeks an MPEG program stream.</summary>
public class MpegProgramContainerBenchmarks
{
    /// <summary>The seconds to seek to.</summary>
    private const double SeekTarget = 0.5;

    /// <summary>The open fixture and the packet used to read it.</summary>
    private ContainerBenchmarkInput? _input;

    /// <summary>Gets or sets the fixture: FFmpeg's MPEG-2 video with MP3 sound, its H.264 video with MP2 sound, which has its access units found, or its MPEG-2 video with linear PCM.</summary>
    [Params("ps-mpeg2-mp3.mpg", "ps-h264-mp2.mpg", "ps-mpeg2-lpcm.mpg")]
    public string File { get; set; } = string.Empty;

    /// <summary>Opens the file.</summary>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    [GlobalSetup]
    public void Setup() => _input = ContainerBenchmarkRuns.Prepare(File);

    /// <summary>Lets go of the file.</summary>
    [GlobalCleanup]
    public void Cleanup() => _input?.Container.Dispose();

    /// <summary>Opens the file and counts its tracks.</summary>
    /// <returns>The number of tracks.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    [Benchmark]
    public int Open() => ContainerBenchmarkRuns.CountTracks(Required.Value(_input).Path, File);

    /// <summary>Reads every packet from the start.</summary>
    /// <returns>The bytes read.</returns>
    [Benchmark]
    public long ReadAll() => ContainerBenchmarkRuns.ReadAll(Required.Value(_input));

    /// <summary>Seeks into the file.</summary>
    /// <returns>Whether the file moved.</returns>
    [Benchmark]
    public bool SeekInside() => Required.Value(_input).Container.Seek(TimeSpan.FromSeconds(SeekTarget));
}
