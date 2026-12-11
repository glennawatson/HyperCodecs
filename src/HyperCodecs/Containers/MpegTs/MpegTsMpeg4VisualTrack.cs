// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Makes the packets of an MPEG-4 Part 2 visual stream, one picture for each PES packet.</summary>
internal static class MpegTsMpeg4VisualTrack
{
    /// <summary>Makes the track from a picture's layer header.</summary>
    /// <param name="bytes">The bytes of the picture, written with start codes.</param>
    /// <param name="number">The track number.</param>
    /// <returns>The track, or <see langword="null"/> when the bytes have no layer header.</returns>
    /// <exception cref="InvalidDataException">The layer header is not valid.</exception>
    internal static MediaTrack? ReadTrack(ReadOnlySpan<byte> bytes, int number)
    {
        Mpeg4VideoObjectLayer? layer;
        try
        {
            layer = Mpeg4LayerFinder.Find(bytes);
        }
        catch (NotSupportedException exception)
        {
            throw new InvalidDataException("The MPEG-4 visual stream uses a tool that is not supported.", exception);
        }

        return layer is null ? null : new(number, MediaTrackKind.Video, MediaCodec.Mpeg4Visual, 0, 0, 0, layer.Width, layer.Height, bytes.ToArray());
    }
}
