// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Platform.Video;

/// <summary>Decides whether the operating system's decoder or the managed one is tried first, the same way on every system.</summary>
public static class SystemDecoderPreference
{
    /// <summary>The pixels a picture needs before the system's decoder is tried first, because hardware pays about 2 ms for each picture (measured with VA-API).</summary>
    private const int MinimumSystemPixels = 640 * 360;

    /// <summary>Finds whether a track's pictures are big enough for the system's decoder to be the first choice.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    public static bool PrefersSystem(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return (long)track.Width * track.Height >= MinimumSystemPixels;
    }
}
