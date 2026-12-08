// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>One media object, the unit ASF carries and readers hand on as a packet; it can lie in several payloads.</summary>
/// <param name="FirstFragment">The index of the first of the object's fragments.</param>
/// <param name="Length">The bytes in the whole object.</param>
/// <param name="Track">The track the object belongs to.</param>
/// <param name="PacketOffset">The file offset of the data packet that holds the object's first fragment.</param>
/// <param name="Time">The presentation time in seconds, preroll taken off.</param>
/// <param name="Duration">The seconds the object lasts, or 0 when the file does not say.</param>
/// <param name="IsKey">Whether decoding can start at the object.</param>
internal readonly record struct AsfObject(int FirstFragment, int Length, int Track, long PacketOffset, double Time, double Duration, bool IsKey)
{
    /// <summary>Gets a value indicating whether every byte of the object was found, so it can be read.</summary>
    internal bool IsComplete { get; init; }
}
