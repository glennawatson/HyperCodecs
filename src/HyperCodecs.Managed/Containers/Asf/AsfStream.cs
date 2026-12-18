// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>One stream of an ASF file, found by its stream number.</summary>
/// <param name="Track">The track the stream is exposed as, or <see langword="null"/> when the stream is not exposed.</param>
/// <param name="FrameSeconds">The seconds each media object lasts when the extended stream properties say, otherwise 0.</param>
/// <param name="BytesPerSecond">For sound, the bytes each second holds when the format says, otherwise 0.</param>
internal readonly record struct AsfStream(MediaTrack? Track, double FrameSeconds, double BytesPerSecond)
{
    /// <summary>The number of stream numbers, which are 1 to 127; slot 0 is never used.</summary>
    internal const int Slots = 128;

    /// <summary>The mask of the stream number in the byte a payload starts with.</summary>
    internal const int NumberMask = Slots - 1;
}
