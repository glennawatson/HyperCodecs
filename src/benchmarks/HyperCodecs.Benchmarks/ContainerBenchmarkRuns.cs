// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Benchmarks;

/// <summary>Runs container workloads against state owned by the benchmark instance.</summary>
internal static class ContainerBenchmarkRuns
{
    /// <summary>Gets the full path to a fixture copied beside the benchmarks.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The fixture path.</returns>
    internal static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>Opens a benchmark fixture and reserves a reusable packet.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The input owned by the calling benchmark.</returns>
    internal static ContainerBenchmarkInput Prepare(string name)
    {
        var path = FixturePath(name);
        return new(Open(path, name), new(), path);
    }

    /// <summary>Opens a fixture without changing the benchmark's existing container position.</summary>
    /// <param name="path">The full fixture path.</param>
    /// <param name="name">The file name for diagnostics.</param>
    /// <returns>The open container.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    internal static MediaContainer Open(string path, string name) =>
        MediaContainers.Open(path) ?? throw new InvalidDataException($"{name} did not open.");

    /// <summary>Opens the fixture long enough to read the track count.</summary>
    /// <param name="path">The full fixture path.</param>
    /// <param name="name">The file name for diagnostics.</param>
    /// <returns>The number of tracks.</returns>
    internal static int CountTracks(string path, string name)
    {
        using var container = Open(path, name);
        return container.Tracks.Count;
    }

    /// <summary>Rewinds the container and sums the lengths of all packets.</summary>
    /// <param name="input">The benchmark instance's input.</param>
    /// <returns>The number of bytes in the packets.</returns>
    internal static long ReadAll(ContainerBenchmarkInput input)
    {
        _ = input.Container.Seek(TimeSpan.Zero);
        var bytes = 0L;
        while (input.Container.ReadPacket(input.Packet))
        {
            bytes += input.Packet.Length;
        }

        return bytes;
    }
}
