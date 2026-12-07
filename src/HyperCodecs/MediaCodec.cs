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
}
