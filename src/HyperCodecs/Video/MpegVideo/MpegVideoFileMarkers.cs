// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Finds start codes without loading an entire elementary stream into memory.</summary>
internal static class MpegVideoFileMarkers
{
    /// <summary>The size of a complete start code including its identifier.</summary>
    internal const int MarkerSize = sizeof(uint);

    /// <summary>The maximum header bytes required to parse an index entry, including four optional matrices.</summary>
    private const int MaximumHeaderSize = 260;

    /// <summary>Gets the three bytes before the marker identifier.</summary>
    private static ReadOnlySpan<byte> Prefix => [0, 0, 1];

    /// <summary>Finds the next marker, including one split between window loads.</summary>
    /// <param name="window">The buffered input file.</param>
    /// <param name="offset">The starting position in the file.</param>
    /// <param name="marker">Receives the next complete start code.</param>
    /// <param name="cancellationToken">Cancels before loading the next window.</param>
    /// <returns>Whether a complete start code remains.</returns>
    internal static bool TryFind(FileWindow window, long offset, out MpegVideoFileMarker marker, CancellationToken cancellationToken)
    {
        while (offset < window.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = window.Get(offset, MarkerSize);
            if (bytes.Length < MarkerSize)
            {
                break;
            }

            var index = bytes.IndexOf(Prefix);
            if (index >= 0 && index < bytes.Length - Prefix.Length)
            {
                marker = new(offset + index, bytes[index + Prefix.Length]);
                return true;
            }

            offset += bytes.Length - Prefix.Length;
        }

        marker = default;
        return false;
    }

    /// <summary>Gets enough of a header payload to read the fields needed by the file index.</summary>
    /// <param name="window">The buffered input file.</param>
    /// <param name="marker">The located start code.</param>
    /// <returns>The available bytes before the following start code, up to the largest indexed header.</returns>
    internal static ReadOnlySpan<byte> ReadHeader(FileWindow window, MpegVideoFileMarker marker)
    {
        var bytes = window.Get(marker.Offset + MarkerSize, MaximumHeaderSize + Prefix.Length);
        var end = bytes.IndexOf(Prefix);
        return bytes[..Math.Min(MaximumHeaderSize, end < 0 ? bytes.Length : end)];
    }
}
