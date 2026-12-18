// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Avi;

/// <summary>Where one chunk of stream data lies in an AVI file, and when it plays.</summary>
/// <param name="Offset">The file offset of the chunk's data.</param>
/// <param name="Length">The bytes of data.</param>
/// <param name="Track">The track the chunk belongs to.</param>
/// <param name="Ordinal">The chunk's place among its stream's chunks, counting empty ones, which the indexes count too.</param>
/// <param name="Time">The presentation time in seconds.</param>
/// <param name="Duration">The seconds the chunk lasts.</param>
internal readonly record struct AviPacket(long Offset, int Length, int Track, int Ordinal, double Time, double Duration)
{
    /// <summary>Gets a value indicating whether decoding can start at this chunk.</summary>
    internal bool IsKey { get; init; }
}
