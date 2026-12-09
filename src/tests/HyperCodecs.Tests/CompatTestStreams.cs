// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.IO.Compression;

namespace HyperCodecs.Tests;

/// <summary>Makes the compressed bytes that the compression helper tests feed to the readers.</summary>
internal static class CompatTestStreams
{
    /// <summary>Compresses bytes into one zlib stream.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The zlib stream.</returns>
    internal static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Compresses bytes into one gzip member.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The gzip member.</returns>
    internal static byte[] Gzip(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Makes bytes that compress and whose values differ.</summary>
    /// <param name="length">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Data(int length) => [.. Enumerable.Range(0, length).Select(static index => (byte)((index * index) >> 3))];
}
