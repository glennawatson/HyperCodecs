// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Names the coding of the stream types a program map table gives (ISO/IEC 13818-1, table 2-34).</summary>
internal static class MpegTsStreamTypes
{
    /// <summary>MPEG-1 video (ISO/IEC 11172-2).</summary>
    internal const int Mpeg1Video = 0x01;

    /// <summary>MPEG-2 video (ISO/IEC 13818-2).</summary>
    internal const int Mpeg2Video = 0x02;

    /// <summary>MPEG-1 audio (ISO/IEC 11172-3).</summary>
    internal const int Mpeg1Audio = 0x03;

    /// <summary>MPEG-2 audio (ISO/IEC 13818-3).</summary>
    internal const int Mpeg2Audio = 0x04;

    /// <summary>AAC in audio data transport stream frames (ISO/IEC 13818-7).</summary>
    internal const int AudioDataTransportStreamAac = 0x0F;

    /// <summary>MPEG-4 Part 2 visual (ISO/IEC 14496-2).</summary>
    internal const int Mpeg4Visual = 0x10;

    /// <summary>H.264 video, also called Advanced Video Coding.</summary>
    internal const int H264 = 0x1B;

    /// <summary>Gets the coding of a stream type.</summary>
    /// <param name="streamType">The stream type.</param>
    /// <returns>The coding, or <see cref="MediaCodec.Unknown"/> for a stream this library does not read. MPEG audio is named MP3 here; the track becomes MP2 for layers 1 and 2.</returns>
    internal static MediaCodec CodecOf(int streamType) => streamType switch
    {
        Mpeg1Video => MediaCodec.Mpeg1Video,
        Mpeg2Video => MediaCodec.Mpeg2Video,
        Mpeg1Audio or Mpeg2Audio => MediaCodec.Mp3,
        AudioDataTransportStreamAac => MediaCodec.Aac,
        Mpeg4Visual => MediaCodec.Mpeg4Visual,
        H264 => MediaCodec.H264,
        _ => MediaCodec.Unknown,
    };
}
