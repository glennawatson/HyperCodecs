// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.Avi;

namespace HyperCodecs.Containers.Asf;

/// <summary>Maps the formats of ASF streams to the codecs this library decodes.</summary>
/// <remarks>
/// ASF streams name their coding the way AVI streams do: pictures by the compression code of a BITMAPINFOHEADER and sound by a
/// WAVE format tag, so the two share one table. Windows Media Audio and Video are not decoded and stay <see cref="MediaCodec.Unknown"/>.
/// </remarks>
internal static class AsfCodecs
{
    /// <summary>The WAVE format tag of raw AAC with an AudioSpecificConfig, as Windows writes it.</summary>
    private const int MpegFourAacTag = 0xA106;

    /// <summary>Gets the codec of a WAVE format tag.</summary>
    /// <param name="tag">The tag, with an extensible format's subtype already taken.</param>
    /// <returns>The codec, or <see cref="MediaCodec.Unknown"/>.</returns>
    internal static MediaCodec AudioCodecOf(int tag) => tag == MpegFourAacTag ? MediaCodec.Aac : AviCodecs.AudioCodecOf(tag);
}
