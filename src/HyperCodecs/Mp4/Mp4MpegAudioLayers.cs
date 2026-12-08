// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp3;

namespace HyperCodecs.Mp4;

/// <summary>
/// The sample entry of MPEG audio in an MP4 file does not say which layer it is: the object type 0x6B or 0x69 covers layers 1, 2 and 3.
/// The layer is in the header of the first sample, so tracks the sample entry calls MP3 are checked against it.
/// </summary>
internal static class Mp4MpegAudioLayers
{
    /// <summary>Makes a track of layer 1 or 2 sound an MP2 track.</summary>
    /// <param name="stream">The file.</param>
    /// <param name="samples">The samples of the file.</param>
    /// <param name="tracks">The tracks, which are changed for MPEG audio that is not layer 3.</param>
    internal static void Refine(Stream stream, Mp4SampleList samples, MediaTrack[] tracks)
    {
        var decided = new bool[tracks.Length];
        Span<byte> header = stackalloc byte[Mp3FrameHeader.Length];
        for (var index = 0; index < samples.Count; index++)
        {
            var track = samples.Track(index);
            if (decided[track] || tracks[track].Codec != MediaCodec.Mp3 || samples.Size(index) < Mp3FrameHeader.Length)
            {
                continue;
            }

            stream.Position = samples.Offset(index);
            if (stream.ReadAtLeast(header, header.Length, false) < header.Length || !Mp3FrameHeader.TryParse(header, out var frame))
            {
                continue;
            }

            decided[track] = true;
            if (frame.Layer != Mp3FrameHeader.Layer3)
            {
                tracks[track] = tracks[track] with { Codec = MediaCodec.Mp2, Configuration = default };
            }
        }
    }
}
