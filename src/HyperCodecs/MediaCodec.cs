// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs;

/// <summary>The ways sound, pictures and captions are coded.</summary>
public enum MediaCodec
{
    /// <summary>A coding this library does not read.</summary>
    Unknown = 0,

    /// <summary>Uncompressed sound as whole numbers, a-law or mu-law.</summary>
    Pcm = 1,

    /// <summary>Uncompressed sound as floating point numbers.</summary>
    PcmFloat = 2,

    /// <summary>MPEG-1, MPEG-2 and MPEG-2.5 Layer III sound.</summary>
    Mp3 = 3,

    /// <summary>AAC sound, Low Complexity.</summary>
    Aac = 4,

    /// <summary>FLAC lossless sound.</summary>
    Flac = 5,

    /// <summary>Vorbis sound.</summary>
    Vorbis = 6,

    /// <summary>Opus sound.</summary>
    Opus = 7,

    /// <summary>A-law companded sound.</summary>
    ALaw = 8,

    /// <summary>Mu-law companded sound.</summary>
    MuLaw = 9,

    /// <summary>H.264 pictures.</summary>
    H264 = 10,

    /// <summary>Plain timed text.</summary>
    Text = 11,

    /// <summary>H.265 pictures.</summary>
    H265 = 12,

    /// <summary>FFV1 lossless video.</summary>
    Ffv1 = 13,

    /// <summary>VP8 pictures.</summary>
    Vp8 = 14,

    /// <summary>VP9 pictures.</summary>
    Vp9 = 15,

    /// <summary>AV1 pictures.</summary>
    Av1 = 16,

    /// <summary>Pictures carried as independent JPEG images.</summary>
    MotionJpeg = 17,

    /// <summary>Pictures carried as independent JPEG 2000 frames or fields.</summary>
    MotionJpeg2000 = 18,

    /// <summary>MPEG-1 video pictures.</summary>
    Mpeg1Video = 19,

    /// <summary>MPEG-2 video pictures (H.262).</summary>
    Mpeg2Video = 20,

    /// <summary>H.263 video pictures.</summary>
    H263 = 21,

    /// <summary>Sorenson Spark pictures, the H.263 variant that Flash Video calls Sorenson H.263.</summary>
    SorensonSpark = 22,

    /// <summary>On2 VP6 pictures stored bottom row first, as AVI and other Video for Windows files hold them.</summary>
    Vp6 = 23,

    /// <summary>On2 VP6 pictures stored top row first, as Flash Video holds them.</summary>
    Vp6Flash = 24,

    /// <summary>On2 VP6 pictures with an alpha plane, stored top row first, as Flash Video holds them.</summary>
    Vp6Alpha = 25,

    /// <summary>MPEG-1 and MPEG-2 Layer I and Layer II sound (MP1 and MP2), including the low sampling frequencies of MPEG-2.</summary>
    Mp2 = 26,

    /// <summary>MPEG-4 Part 2 Visual pictures (ISO/IEC 14496-2 Simple and Advanced Simple Profile), the codec Xvid, DivX and FFmpeg's "mpeg4" write.</summary>
    Mpeg4Visual = 27,

    /// <summary>Flash Screen Video version 1 pictures, lossless blocks of zlib-compressed pixels.</summary>
    ScreenVideo = 28,

    /// <summary>Flash Screen Video version 2 pictures, which add 15-bit and palette colour, partial blocks and zlib priming.</summary>
    ScreenVideo2 = 29,
}
