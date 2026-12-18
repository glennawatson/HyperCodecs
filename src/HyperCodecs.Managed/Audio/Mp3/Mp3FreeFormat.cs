// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mp3;

/// <summary>
/// Works out the frame length of a free format stream, which uses the bit rate code 0. The header does not give the length, so it is the
/// distance to the next header of the same stream. Every frame is then that many bytes, plus one slot for the frames that are padded.
/// </summary>
internal static class Mp3FreeFormat
{
    /// <summary>The first sync byte.</summary>
    private const byte SyncFirst = 0xFF;

    /// <summary>The bits of the third header byte that stay the same in a stream: the bit rate code and the sample rate code.</summary>
    private const int StableThirdByte = 0xFC;

    /// <summary>The bits of the fourth header byte that stay the same in a stream: the channel mode.</summary>
    private const int StableFourthByte = 0xC0;

    /// <summary>Finds the bytes in a frame that is not padded.</summary>
    /// <param name="data">The bytes from the start of a frame, with at least the next frame's header after it.</param>
    /// <param name="header">The header of the frame.</param>
    /// <returns>The length, or -1 when no header of the same stream follows.</returns>
    internal static int FindUnpaddedLength(ReadOnlySpan<byte> data, in Mp3FrameHeader header)
    {
        var padding = header.HasPadding ? header.PaddingBytes : 0;
        for (var next = Mp3FrameHeader.Length + padding; next + Mp3FrameHeader.Length <= data.Length; next++)
        {
            if (data[next] == SyncFirst && IsSameHeader(data, data[next..]))
            {
                return next - padding;
            }
        }

        return -1;
    }

    /// <summary>Gives a free format header its frame length.</summary>
    /// <param name="header">The header.</param>
    /// <param name="unpaddedLength">The bytes in a frame that is not padded.</param>
    /// <returns>The header with its length.</returns>
    internal static Mp3FrameHeader WithLength(in Mp3FrameHeader header, int unpaddedLength) =>
        header with { FrameLength = unpaddedLength + (header.HasPadding ? header.PaddingBytes : 0) };

    /// <summary>Tells whether a later header has the same version, layer, protection, rates and channel mode as the first.</summary>
    /// <param name="first">The bytes of the first header.</param>
    /// <param name="candidate">The bytes at the later place.</param>
    /// <returns>Whether they match.</returns>
    private static bool IsSameHeader(ReadOnlySpan<byte> first, ReadOnlySpan<byte> candidate) =>
        candidate[1] == first[1]
        && ((candidate[2] ^ first[2]) & StableThirdByte) == 0
        && ((candidate[3] ^ first[3]) & StableFourthByte) == 0;
}
