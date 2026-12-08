// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Names the stream types of a program stream: the program stream map's (ISO/IEC 13818-1, table 2-34) and the private stream 1 sub-streams this library reads.</summary>
internal static class MpegProgramStreamTypes
{
    /// <summary>A video stream the program stream map does not list; its bytes say whether it is MPEG video or H.264.</summary>
    internal const int Unspecified = 0;

    /// <summary>Linear PCM in private stream 1, as DVD-Video holds it. No program stream map gives this type; it is made up here.</summary>
    internal const int DvdLinearPcm = 0x80;

    /// <summary>The first sub-stream identifier of linear PCM in private stream 1.</summary>
    private const byte FirstLinearPcm = 0xA0;

    /// <summary>The last sub-stream identifier of linear PCM in private stream 1.</summary>
    private const byte LastLinearPcm = 0xA7;

    /// <summary>Gets the coding of a stream type.</summary>
    /// <param name="streamType">The stream type.</param>
    /// <returns>
    /// The coding, or <see cref="MediaCodec.Unknown"/> for a stream this library does not read, such as MPEG-4 part 2 video
    /// (stream type 0x10), which no decoder here reads.
    /// </returns>
    internal static MediaCodec CodecOf(int streamType) => streamType == DvdLinearPcm ? MediaCodec.Pcm : MpegTsStreamTypes.CodecOf(streamType);

    /// <summary>Checks for a linear PCM sub-stream of private stream 1.</summary>
    /// <param name="subStreamIdentifier">The sub-stream identifier, the first byte after the packetized elementary stream header.</param>
    /// <returns>Whether the sub-stream is linear PCM; AC-3, DTS and sub-pictures are not read.</returns>
    internal static bool IsLinearPcm(byte subStreamIdentifier) => subStreamIdentifier is >= FirstLinearPcm and <= LastLinearPcm;
}
