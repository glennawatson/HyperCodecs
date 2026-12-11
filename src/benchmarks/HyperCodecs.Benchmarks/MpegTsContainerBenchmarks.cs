// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Opens, reads and seeks an MPEG transport stream.</summary>
public class MpegTsContainerBenchmarks
{
    /// <summary>FFmpeg's H.264 file with AAC sound.</summary>
    private const string File = "ts-h264-aac.ts";

    /// <summary>The seconds to seek to.</summary>
    private const double SeekTarget = 0.5;

    /// <summary>The open fixture and the packet used to read it.</summary>
    private ContainerBenchmarkInput? _input;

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
