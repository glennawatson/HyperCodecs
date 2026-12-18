// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A temporary folder that stands in for <c>/dev/dri</c>: tests fill it with render node files of their choosing and it deletes itself when disposed.</summary>
internal sealed class VaTestFolder : IDisposable
{
    /// <summary>The folder of the real render nodes.</summary>
    private const string RealFolder = "/dev/dri";

    /// <summary>The start of the names of render nodes.</summary>
    private const string NodePrefix = "renderD";

    /// <summary>Initializes a new instance of the <see cref="VaTestFolder"/> class.</summary>
    internal VaTestFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"hypercodecs-va-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(Path);
    }

    /// <summary>Gets the path of the folder.</summary>
    internal string Path { get; }

    /// <summary>Deletes the folder.</summary>
    public void Dispose() => Directory.Delete(Path, recursive: true);

    /// <summary>Lists the render nodes of this machine, in name order.</summary>
    /// <returns>The paths, or none when the machine has no render node or the process cannot see them.</returns>
    internal static string[] RealNodes()
    {
        if (!Directory.Exists(RealFolder))
        {
            return [];
        }

        var nodes = Directory.GetFileSystemEntries(RealFolder, $"{NodePrefix}*");
        Array.Sort(nodes, StringComparer.Ordinal);
        return nodes;
    }

    /// <summary>Adds a render node file that is a link to a real render node.</summary>
    /// <param name="name">The name of the file in the folder.</param>
    /// <param name="target">The path of the real node.</param>
    internal void AddLink(string name, string target) => _ = File.CreateSymbolicLink(System.IO.Path.Combine(Path, name), target);

    /// <summary>Adds a render node file that is a plain file, which opens but is no graphics driver.</summary>
    /// <param name="name">The name of the file in the folder.</param>
    internal void AddFile(string name) => File.WriteAllBytes(System.IO.Path.Combine(Path, name), [0]);

    /// <summary>Adds a render node name that is a folder, which cannot be opened for reading and writing.</summary>
    /// <param name="name">The name of the folder in the folder.</param>
    internal void AddFolder(string name) => _ = Directory.CreateDirectory(System.IO.Path.Combine(Path, name));
}
