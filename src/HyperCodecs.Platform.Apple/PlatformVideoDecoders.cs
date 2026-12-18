// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Platform.Video;

/// <summary>Makes the decoder for a picture track: the one the operating system provides when it has one for the coding, otherwise the one written in C#.</summary>
public static class PlatformVideoDecoders
{
    /// <summary>Makes a decoder.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>The decoder, or <see langword="null"/> when no decoder reads the track's coding.</returns>
    public static VideoDecoder? Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return SystemDecoderPreference.PrefersSystem(track) ? TryCreate(track, out _) ?? VideoDecoders.Create(track) : VideoDecoders.Create(track) ?? TryCreate(track, out _);
    }

    /// <summary>Makes the operating system's decoder for a track.</summary>
    /// <param name="track">The picture track.</param>
    /// <param name="reason">Receives why there is no decoder, when there is none.</param>
    /// <returns>The decoder, or <see langword="null"/> when this system has none for the coding.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static VideoDecoder? TryCreate(MediaTrack track, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(track);
        return SystemVideoDecoders.TryCreate(track, out reason);
    }
}
