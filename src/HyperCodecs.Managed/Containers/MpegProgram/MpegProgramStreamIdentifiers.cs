// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>The start code values after the 00 00 01 prefix: the stream identifiers of ISO/IEC 11172-1 §2.4.4.2 and H.222.0 table 2-22.</summary>
internal static class MpegProgramStreamIdentifiers
{
    /// <summary>The program end code, after the last pack.</summary>
    internal const byte ProgramEnd = 0xB9;

    /// <summary>The pack header.</summary>
    internal const byte Pack = 0xBA;

    /// <summary>The first start code that has a packet length; the system header.</summary>
    internal const byte SystemHeader = 0xBB;

    /// <summary>The program stream map, which names the stream type of each elementary stream.</summary>
    internal const byte ProgramStreamMap = 0xBC;

    /// <summary>Private stream 1, which carries AC-3, DTS, linear PCM and sub-pictures behind a sub-stream identifier.</summary>
    internal const byte PrivateStream1 = 0xBD;

    /// <summary>The first MPEG audio stream.</summary>
    private const byte FirstAudio = 0xC0;

    /// <summary>The last MPEG audio stream.</summary>
    private const byte LastAudio = 0xDF;

    /// <summary>The first video stream.</summary>
    private const byte FirstVideo = 0xE0;

    /// <summary>The last video stream.</summary>
    private const byte LastVideo = 0xEF;

    /// <summary>Checks for an MPEG audio stream identifier.</summary>
    /// <param name="identifier">The stream identifier.</param>
    /// <returns>Whether the identifier is one of the 32 audio streams.</returns>
    internal static bool IsAudio(byte identifier) => identifier is >= FirstAudio and <= LastAudio;

    /// <summary>Checks for a video stream identifier.</summary>
    /// <param name="identifier">The stream identifier.</param>
    /// <returns>Whether the identifier is one of the 16 video streams.</returns>
    internal static bool IsVideo(byte identifier) => identifier is >= FirstVideo and <= LastVideo;
}
