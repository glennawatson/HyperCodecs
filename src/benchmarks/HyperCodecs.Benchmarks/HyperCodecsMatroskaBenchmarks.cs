// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Opens a Matroska file, reads all its packets, and seeks in it.</summary>
public class HyperCodecsMatroskaBenchmarks
{
    /// <summary>The file with pictures, sound and subtitles.</summary>
    private const string MixedFile = "av-h264-aac-text.mkv";

    /// <summary>The seconds to seek to.</summary>
    private const double SeekTarget = 1.0;

    /// <summary>The open fixture and the packet used to read it.</summary>
    private ContainerBenchmarkInput? _input;

    /// <summary>Opens the file for the read and seek benchmarks.</summary>
    [GlobalSetup]
    public void Setup() => _input = ContainerBenchmarkRuns.Prepare(MixedFile);

    /// <summary>Lets go of the file.</summary>
    [GlobalCleanup]
    public void Cleanup() => _input?.Container.Dispose();

    /// <summary>Opens the file and counts its tracks.</summary>
    /// <returns>The number of tracks.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    [Benchmark]
    public int Open() => ContainerBenchmarkRuns.CountTracks(ContainerBenchmarkRuns.FixturePath(MixedFile), MixedFile);

    /// <summary>Reads every packet from the start.</summary>
    /// <returns>The bytes read.</returns>
    [Benchmark]
    public long ReadAll() => ContainerBenchmarkRuns.ReadAll(Required.Value(_input));

    /// <summary>Seeks into the file.</summary>
    /// <returns>Whether the file moved.</returns>
    [Benchmark]
    public bool SeekInside() => Required.Value(_input).Container.Seek(TimeSpan.FromSeconds(SeekTarget));
}
