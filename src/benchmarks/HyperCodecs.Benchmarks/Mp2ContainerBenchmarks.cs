// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Opens, reads and seeks in MPEG audio layer 1 and 2 files and in the other containers that carry them.</summary>
public class Mp2ContainerBenchmarks
{
    /// <summary>The seconds to seek to.</summary>
    private const double SeekTarget = 1.0;

    /// <summary>The container, opened once for the read and seek benchmarks.</summary>
    private MediaContainer? _container;

    /// <summary>The packet the read and seek benchmarks fill.</summary>
    private MediaPacket? _packet;

    /// <summary>Gets or sets the file under test.</summary>
    [Params("mp2-stereo-44100-192k.mp2", "mp1-stereo-44100-384k.mp1", "ts-mp2-stereo.ts", "avi-mp2-stereo.avi", "mkv-mp2-stereo.mkv", "mp4-mp2-stereo.mp4")]
    public string Source { get; set; } = "mp2-stereo-44100-192k.mp2";

    /// <summary>Opens the file for the read and seek benchmarks.</summary>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _packet = new();
        _container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", Source))
            ?? throw new InvalidDataException($"{Source} did not open.");
    }

    /// <summary>Lets go of the file.</summary>
    [GlobalCleanup]
    public void Cleanup() => _container?.Dispose();

    /// <summary>Opens the file and takes in its headers.</summary>
    /// <returns>The tracks found.</returns>
    [Benchmark]
    public int Open()
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", Source));
        return container?.Tracks.Count ?? 0;
    }

    /// <summary>Reads every packet of the open file from the start.</summary>
    /// <returns>The bytes read.</returns>
    [Benchmark]
    public long ReadAll()
    {
        _ = Required.Value(_container).Seek(TimeSpan.Zero);
        var total = 0L;
        while (_container.ReadPacket(Required.Value(_packet)))
        {
            total += Required.Value(_packet).Length;
        }

        return total;
    }

    /// <summary>Seeks into the file and reads a packet.</summary>
    /// <returns>The bytes of the packet.</returns>
    [Benchmark]
    public int SeekAndRead()
    {
        _ = Required.Value(_container).Seek(TimeSpan.FromSeconds(SeekTarget));
        return _container.ReadPacket(Required.Value(_packet)) ? Required.Value(_packet).Length : 0;
    }
}
