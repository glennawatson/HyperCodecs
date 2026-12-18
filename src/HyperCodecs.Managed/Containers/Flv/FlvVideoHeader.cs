// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Flv;

/// <summary>The VideoTagHeader of an FLV video tag, Adobe's Video File Format Specification version 10.1, section E.4.3.1.</summary>
/// <param name="FrameType">The frame type: 1 key frame, 2 inter frame, 3 disposable inter frame, 4 generated key frame, 5 information or command.</param>
/// <param name="CodecIdentifier">The codec: 2 Sorenson H.263, 3 screen video, 4 On2 VP6, 5 VP6 with alpha, 6 screen video 2, 7 AVC.</param>
/// <param name="PacketType">For AVC, 0 for the decoder configuration record, 1 for NAL units and 2 for the end of the sequence; otherwise 1.</param>
/// <param name="CompositionOffset">For AVC NAL units, the signed composition time offset in milliseconds; otherwise 0.</param>
/// <param name="HeaderLength">The bytes before the codec's own data, including the VP6 size adjustment byte.</param>
internal readonly record struct FlvVideoHeader(int FrameType, int CodecIdentifier, int PacketType, int CompositionOffset, int HeaderLength)
{
    /// <summary>The Sorenson H.263 codec number.</summary>
    internal const int SorensonCodec = 2;

    /// <summary>The screen video codec number.</summary>
    internal const int ScreenVideoCodec = 3;

    /// <summary>The On2 VP6 codec number.</summary>
    internal const int Vp6Codec = 4;

    /// <summary>The On2 VP6 with alpha channel codec number.</summary>
    internal const int Vp6AlphaCodec = 5;

    /// <summary>The screen video version 2 codec number.</summary>
    internal const int ScreenVideo2Codec = 6;

    /// <summary>The AVC codec number.</summary>
    internal const int AvcCodec = 7;

    /// <summary>The AVC packet type of a decoder configuration record.</summary>
    internal const int ConfigurationPacket = 0;

    /// <summary>The AVC packet type of NAL units.</summary>
    internal const int DataPacket = 1;

    /// <summary>The largest header this reader needs to see: the AVC header with its composition time.</summary>
    internal const int MaximumLength = AvcHeaderLength;

    /// <summary>The frame type of a key frame.</summary>
    private const int KeyFrame = 1;

    /// <summary>The frame type of a key frame a server generated.</summary>
    private const int GeneratedKeyFrame = 4;

    /// <summary>The frame type of an information or command frame, which holds no picture.</summary>
    private const int CommandFrame = 5;

    /// <summary>The bit that Enhanced RTMP uses to mark its extended header, which this reader does not interpret.</summary>
    private const int ExtendedHeaderFlag = 0x80;

    /// <summary>The bits of the frame type and codec fields.</summary>
    private const int FieldBits = 4;

    /// <summary>The bits of the codec field.</summary>
    private const int FieldMask = 0x0F;

    /// <summary>The bytes of the AVC header: the common byte, the packet type and the 24-bit composition time.</summary>
    private const int AvcHeaderLength = 5;

    /// <summary>The offset of the AVC composition time.</summary>
    private const int CompositionAt = 2;

    /// <summary>The bytes of the VP6 header: the common byte and the size adjustment byte.</summary>
    private const int Vp6HeaderLength = 2;

    /// <summary>The shift that sign-extends a 24-bit number in a 32-bit integer.</summary>
    private const int SignExtendShift = 8;

    /// <summary>Gets whether decoding can start at this frame.</summary>
    internal bool IsKey => FrameType is KeyFrame or GeneratedKeyFrame;

    /// <summary>Gets whether the tag carries a picture, rather than a configuration, end marker or command.</summary>
    internal bool HoldsPicture => FrameType != CommandFrame && (CodecIdentifier != AvcCodec || PacketType == DataPacket);

    /// <summary>Reads the header from the start of the tag's data.</summary>
    /// <param name="data">The tag data, which may be shorter than <see cref="MaximumLength"/>.</param>
    /// <returns>The header, or null when the data is too short or uses the Enhanced RTMP extended header.</returns>
    internal static FlvVideoHeader? Read(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty || (data[0] & ExtendedHeaderFlag) != 0)
        {
            return null;
        }

        var frameType = data[0] >> FieldBits;
        var codec = data[0] & FieldMask;
        return codec switch
        {
            _ when frameType == CommandFrame => new(frameType, codec, DataPacket, 0, 1),
            AvcCodec when data.Length >= AvcHeaderLength =>
                new(frameType, codec, data[1], (FlvTagHeader.ReadUInt24(data[CompositionAt..]) << SignExtendShift) >> SignExtendShift, AvcHeaderLength),
            Vp6Codec or Vp6AlphaCodec when data.Length >= Vp6HeaderLength => new(frameType, codec, DataPacket, 0, Vp6HeaderLength),
            AvcCodec or Vp6Codec or Vp6AlphaCodec => null,
            _ => new(frameType, codec, DataPacket, 0, 1),
        };
    }
}
