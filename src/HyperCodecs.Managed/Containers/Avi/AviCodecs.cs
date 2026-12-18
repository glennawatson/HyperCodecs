// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Containers.Avi;

/// <summary>Maps the compression codes of AVI stream formats to the codecs this library decodes.</summary>
/// <remarks>
/// Video streams name their coding with a four-character code, which encoders write in either case, so codes are compared after
/// making their letters upper case. Sound streams name theirs with a WAVE format tag.
/// </remarks>
internal static class AviCodecs
{
    /// <summary>The WAVE format tag of MPEG Layer I and II sound.</summary>
    private const int Mp2Tag = 0x0050;

    /// <summary>The WAVE format tag of MPEG Layer III sound.</summary>
    private const int Mp3Tag = 0x0055;

    /// <summary>The WAVE format tag FFmpeg and others write for raw AAC.</summary>
    private const int AacTag = 0x00FF;

    /// <summary>The WAVE format tag FAAD writes for raw AAC.</summary>
    private const int FaadAacTag = 0x706D;

    /// <summary>The bits between bytes of a four-character code.</summary>
    private const int ByteBits = 8;

    /// <summary>The value that turns a lower-case ASCII letter into upper case.</summary>
    private const int CaseBit = 0x20;

    /// <summary>The video codes in upper case, each with its codec; built once and never changed.</summary>
    private static readonly Dictionary<uint, MediaCodec> VideoCodes = new()
    {
        [CodeOf("VP60")] = MediaCodec.Vp6,
        [CodeOf("VP61")] = MediaCodec.Vp6,
        [CodeOf("VP62")] = MediaCodec.Vp6,
        [CodeOf("VP6F")] = MediaCodec.Vp6Flash,
        [CodeOf("FLV4")] = MediaCodec.Vp6Flash,
        [CodeOf("VP6A")] = MediaCodec.Vp6Alpha,
        [CodeOf("MJPG")] = MediaCodec.MotionJpeg,
        [CodeOf("AVRN")] = MediaCodec.MotionJpeg,
        [CodeOf("DMB1")] = MediaCodec.MotionJpeg,
        [CodeOf("H264")] = MediaCodec.H264,
        [CodeOf("X264")] = MediaCodec.H264,
        [CodeOf("AVC1")] = MediaCodec.H264,
        [CodeOf("DAVC")] = MediaCodec.H264,
        [CodeOf("H263")] = MediaCodec.H263,
        [CodeOf("U263")] = MediaCodec.H263,
        [CodeOf("S263")] = MediaCodec.H263,
        [CodeOf("FLV1")] = MediaCodec.SorensonSpark,
        [CodeOf("MPG1")] = MediaCodec.Mpeg1Video,
        [CodeOf("PIM1")] = MediaCodec.Mpeg1Video,
        [CodeOf("MPG2")] = MediaCodec.Mpeg2Video,
        [CodeOf("PIM2")] = MediaCodec.Mpeg2Video,
        [CodeOf("MPEG")] = MediaCodec.Mpeg2Video,
        [CodeOf("XVID")] = MediaCodec.Mpeg4Visual,
        [CodeOf("DIVX")] = MediaCodec.Mpeg4Visual,
        [CodeOf("DX50")] = MediaCodec.Mpeg4Visual,
        [CodeOf("FMP4")] = MediaCodec.Mpeg4Visual,
        [CodeOf("MP4V")] = MediaCodec.Mpeg4Visual,
        [CodeOf("DIV1")] = MediaCodec.Mpeg4Visual,
        [CodeOf("BLZ0")] = MediaCodec.Mpeg4Visual,
        [CodeOf("MP4S")] = MediaCodec.Mpeg4Visual,
        [CodeOf("M4S2")] = MediaCodec.Mpeg4Visual,
        [CodeOf("XVIX")] = MediaCodec.Mpeg4Visual,
        [CodeOf("RMP4")] = MediaCodec.Mpeg4Visual,
        [CodeOf("SEDG")] = MediaCodec.Mpeg4Visual,
        [CodeOf("WV1F")] = MediaCodec.Mpeg4Visual,
        [CodeOf("DXGM")] = MediaCodec.Mpeg4Visual,
        [CodeOf("VP80")] = MediaCodec.Vp8,
        [CodeOf("FFV1")] = MediaCodec.Ffv1,
    };

    /// <summary>Gets the codec of a video four-character code.</summary>
    /// <param name="code">The code as stored, least significant byte first.</param>
    /// <returns>The codec, or <see cref="MediaCodec.Unknown"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static MediaCodec VideoCodecOf(uint code) => VideoCodes.GetValueOrDefault(UpperCase(code));

    /// <summary>Gets the codec of a WAVE format tag.</summary>
    /// <param name="tag">The tag, with an extensible format's subtype already taken.</param>
    /// <returns>The codec, or <see cref="MediaCodec.Unknown"/>.</returns>
    internal static MediaCodec AudioCodecOf(int tag) => tag switch
    {
        Mp2Tag => MediaCodec.Mp2,
        Mp3Tag => MediaCodec.Mp3,
        AacTag or FaadAacTag => MediaCodec.Aac,
        _ => WaveFileHeader.UncompressedCodecOf(tag),
    };

    /// <summary>Makes the letters of a four-character code upper case.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The code with each lower-case ASCII letter made upper case.</returns>
    private static uint UpperCase(uint code)
    {
        var result = 0U;
        for (var shift = 0; shift < sizeof(uint) * ByteBits; shift += ByteBits)
        {
            var character = (code >> shift) & byte.MaxValue;
            result |= (character is >= 'a' and <= 'z' ? character - CaseBit : character) << shift;
        }

        return result;
    }

    /// <summary>Packs four characters into a code the way a file stores them, first character in the lowest byte.</summary>
    /// <param name="text">The four characters.</param>
    /// <returns>The code.</returns>
    private static uint CodeOf(string text)
    {
        var code = 0U;
        for (var index = text.Length - 1; index >= 0; index--)
        {
            code = (code << ByteBits) | text[index];
        }

        return code;
    }
}
