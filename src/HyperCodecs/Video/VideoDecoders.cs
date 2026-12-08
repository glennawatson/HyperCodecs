// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;
using HyperCodecs.H265;
using HyperCodecs.Mjpeg;
using HyperCodecs.Video.Av1;
using HyperCodecs.Video.Ffv1;
using HyperCodecs.Video.H263;
using HyperCodecs.Video.Mpeg4;
using HyperCodecs.Video.MpegVideo;
using HyperCodecs.Video.ScreenVideo;
using HyperCodecs.Video.Vp6;
using HyperCodecs.Video.Vp8;
using HyperCodecs.Video.Vp9;

namespace HyperCodecs;

/// <summary>Makes the decoder for a picture track.</summary>
public static class VideoDecoders
{
    /// <summary>Finds how many pictures a track lets come before another in decoding order and after it in output order.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>The number of pictures, or -1 when the track's coding or configuration cannot be read.</returns>
    public static int ReorderDepth(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return track.Kind != MediaTrackKind.Video ? -1 : track.Codec switch
        {
            MediaCodec.H264 => H264Decoder.ReorderDepth(track),
            MediaCodec.H265 => H265Decoder.ReorderDepth(track),
            MediaCodec.Ffv1 => Ffv1Decoder.ReorderDepth(track),
            MediaCodec.Vp8 => Vp8Decoder.ReorderDepth(track),
            MediaCodec.Vp9 => Vp9Decoder.ReorderDepth(track),
            MediaCodec.H263 or MediaCodec.SorensonSpark => H263Decoder.ReorderDepth(track),
            MediaCodec.Av1 => Av1Decoder.ReorderDepth(track),
            MediaCodec.MotionJpeg => MotionJpegDecoder.ReorderDepth(track),
            MediaCodec.MotionJpeg2000 => MotionJpeg2000Decoder.ReorderDepth(track),
            MediaCodec.Mpeg1Video or MediaCodec.Mpeg2Video => MpegVideoDecoder.ReorderDepth(track),
            MediaCodec.Vp6 or MediaCodec.Vp6Flash or MediaCodec.Vp6Alpha => Vp6Decoder.ReorderDepth(track),
            MediaCodec.Mpeg4Visual => Mpeg4Decoder.ReorderDepth(track),
            MediaCodec.ScreenVideo or MediaCodec.ScreenVideo2 => ScreenVideoDecoder.ReorderDepth(track),
            _ => -1,
        };
    }

    /// <summary>Makes a decoder.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>The decoder, or <see langword="null"/> when this library does not decode the track's coding.</returns>
    public static VideoDecoder? Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.Kind != MediaTrackKind.Video)
        {
            return null;
        }

        try
        {
            return track.Codec switch
            {
                MediaCodec.H264 => H264Decoder.Create(track),
                MediaCodec.H265 => H265Decoder.Create(track),
                MediaCodec.Ffv1 => Ffv1Decoder.Create(track),
                MediaCodec.Vp8 => Vp8Decoder.Create(track),
                MediaCodec.Vp9 => Vp9Decoder.Create(track),
                MediaCodec.H263 or MediaCodec.SorensonSpark => H263Decoder.Create(track),
                MediaCodec.Av1 => Av1Decoder.Create(track),
                MediaCodec.MotionJpeg => MotionJpegDecoder.Create(track),
                MediaCodec.MotionJpeg2000 => MotionJpeg2000Decoder.Create(track),
                MediaCodec.Mpeg1Video or MediaCodec.Mpeg2Video => MpegVideoDecoder.Create(track),
                MediaCodec.Vp6 or MediaCodec.Vp6Flash or MediaCodec.Vp6Alpha => Vp6Decoder.Create(track),
                MediaCodec.Mpeg4Visual => Mpeg4Decoder.Create(track),
                MediaCodec.ScreenVideo or MediaCodec.ScreenVideo2 => ScreenVideoDecoder.Create(track),
                _ => null,
            };
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
