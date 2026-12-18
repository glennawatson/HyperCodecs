// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Flv;

/// <summary>Where one coded picture or sound frame lies in an FLV file, and when it plays.</summary>
/// <param name="Offset">The file offset of the codec's data, after the tag and codec headers.</param>
/// <param name="Length">The bytes of codec data.</param>
/// <param name="IsVideo">Whether the packet belongs to the video stream rather than the audio stream.</param>
/// <param name="DecodeTime">The tag time in milliseconds.</param>
/// <param name="CompositionOffset">The AVC composition offset in milliseconds, added to the decode time to get the presentation time.</param>
/// <param name="IsKey">Whether decoding can start at this packet.</param>
internal readonly record struct FlvPacket(long Offset, int Length, bool IsVideo, int DecodeTime, int CompositionOffset, bool IsKey)
{
    /// <summary>Gets the milliseconds until the next packet of the same stream, or the previous gap for the last packet.</summary>
    internal int Duration { get; init; }

    /// <summary>Gets the presentation time in milliseconds.</summary>
    internal long PresentationTime => (long)DecodeTime + CompositionOffset;
}
