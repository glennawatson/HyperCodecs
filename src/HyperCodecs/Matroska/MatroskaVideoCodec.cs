// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Matroska;

/// <summary>Identifies the coded packets accepted by the Matroska video writer.</summary>
public enum MatroskaVideoCodec
{
    /// <summary>No codec mapping was selected.</summary>
    Unspecified = 0,

    /// <summary>AVC access units with length-prefixed NAL units and an AVC decoder configuration record.</summary>
    H264 = 1,

    /// <summary>HEVC access units with length-prefixed NAL units and an HEVC decoder configuration record.</summary>
    H265 = 2,

    /// <summary>Complete JPEG images with no private configuration.</summary>
    MotionJpeg = 3,

    /// <summary>VP8 frames with no private configuration.</summary>
    Vp8 = 4,

    /// <summary>VP9 frames with optional VP9 codec feature metadata.</summary>
    Vp9 = 5,

    /// <summary>FFV1 version 3 or later frames with an RFC 9043 Configuration Record.</summary>
    Ffv1 = 6,

    /// <summary>AV1 frames with an AV1 codec configuration record.</summary>
    Av1 = 7,

    /// <summary>MPEG-1 video coded as elementary video sequences without private configuration.</summary>
    Mpeg1Video = 8,

    /// <summary>MPEG-2 video coded as elementary video sequences without private configuration.</summary>
    Mpeg2Video = 9,
}
