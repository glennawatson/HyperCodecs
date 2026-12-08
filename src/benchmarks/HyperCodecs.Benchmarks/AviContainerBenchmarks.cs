// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Opens, reads and seeks an AVI file.</summary>
public class AviContainerBenchmarks
{
    /// <summary>FFmpeg's Sorenson Spark file with MP3 sound, interleaved with an original index.</summary>
    private const string File = "avi-flv1-mp3.avi";

    /// <summary>The seconds to seek to.</summary>
    private const double SeekTarget = 0.5;

    /// <summary>The path of the file.</summary>
    private string _path = string.Empty;

    /// <summary>The file, opened once for the read and seek benchmarks.</summary>
    private MediaContainer? _container;

    /// <summary>The packet the read benchmark fills.</summary>
    private MediaPacket? _packet;

    /// <summary>Opens the file.</summary>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _path = Path.Combine(AppContext.BaseDirectory, "Fixtures", File);
        _container = MediaContainers.Open(_path) ?? throw new InvalidDataException($"{File} did not open.");
        _packet = new();
    }

    /// <summary>Lets go of the file.</summary>
    [GlobalCleanup]
    public void Cleanup() => _container?.Dispose();

    /// <summary>Opens the file and counts its tracks.</summary>
    /// <returns>The number of tracks.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    [Benchmark]
    public int Open()
    {
        using var container = MediaContainers.Open(_path) ?? throw new InvalidDataException($"{File} did not open.");
        return container.Tracks.Count;
    }

    /// <summary>Reads every packet from the start.</summary>
    /// <returns>The bytes read.</returns>
    [Benchmark]
    public long ReadAll()
    {
        _ = Required.Value(_container).Seek(TimeSpan.Zero);
        var bytes = 0L;
        while (_container.ReadPacket(Required.Value(_packet)))
        {
            bytes += Required.Value(_packet).Length;
        }

        return bytes;
    }

    /// <summary>Seeks into the file.</summary>
    /// <returns>Whether the file moved.</returns>
    [Benchmark]
    public bool SeekInside() => Required.Value(_container).Seek(TimeSpan.FromSeconds(SeekTarget));
}
