// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video;

/// <summary>The sample geometry and chroma siting of a YUV4MPEG2 stream.</summary>
public enum Yuv4Mpeg2Chroma
{
    /// <summary>4:2:0 with JPEG or MPEG-1 sample siting.</summary>
    Yuv420Jpeg = 0,

    /// <summary>4:2:0 with MPEG-2 sample siting.</summary>
    Yuv420Mpeg2 = 1,

    /// <summary>4:2:0 with PAL-DV sample siting.</summary>
    Yuv420PalDv = 2,

    /// <summary>4:1:1 with cosited chroma samples.</summary>
    Yuv411 = 3,

    /// <summary>4:2:2 with cosited chroma samples.</summary>
    Yuv422 = 4,

    /// <summary>4:4:4 with full-size chroma planes.</summary>
    Yuv444 = 5,

    /// <summary>4:4:4 with an additional full-size alpha plane.</summary>
    Yuv444Alpha = 6,

    /// <summary>Luma only, with no chroma or alpha planes.</summary>
    Monochrome = 7,
}
