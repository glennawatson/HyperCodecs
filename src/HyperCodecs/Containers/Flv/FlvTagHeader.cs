// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.Flv;

/// <summary>The eleven fixed bytes of an FLV tag in Adobe's Video File Format Specification version 10.1, section E.4.1.</summary>
/// <param name="Type">The tag type: 8 for audio, 9 for video, 18 for script data.</param>
/// <param name="DataSize">The bytes after the stream number up to the end of the tag.</param>
/// <param name="Time">The time in milliseconds, a signed value whose top eight bits come from the extended field.</param>
/// <param name="IsFiltered">Whether the tag needs pre-processing such as decryption before it can be read.</param>
internal readonly record struct FlvTagHeader(int Type, int DataSize, int Time, bool IsFiltered)
{
    /// <summary>The bytes in a tag header.</summary>
    internal const int Size = 11;

    /// <summary>The bytes in each back-pointer between tags.</summary>
    internal const int PreviousSizeBytes = sizeof(uint);

    /// <summary>The tag type of audio data.</summary>
    internal const int AudioType = 8;

    /// <summary>The tag type of video data.</summary>
    internal const int VideoType = 9;

    /// <summary>The tag type of script data.</summary>
    internal const int ScriptType = 18;

    /// <summary>The bit marking a filtered tag.</summary>
    private const int FilterFlag = 0x20;

    /// <summary>The bits holding the tag type.</summary>
    private const int TypeMask = 0x1F;

    /// <summary>The offset of the data size.</summary>
    private const int DataSizeAt = 1;

    /// <summary>The offset of the low 24 bits of the time.</summary>
    private const int TimeAt = 4;

    /// <summary>The offset of the top eight bits of the time.</summary>
    private const int ExtendedTimeAt = 7;

    /// <summary>The shift that places the extended time byte above the 24-bit field.</summary>
    private const int ExtendedTimeShift = 24;

    /// <summary>Reads a tag header.</summary>
    /// <param name="data">At least <see cref="Size"/> bytes from the start of the tag.</param>
    /// <returns>The header.</returns>
    internal static FlvTagHeader Read(ReadOnlySpan<byte> data) => new(
        data[0] & TypeMask,
        ReadUInt24(data[DataSizeAt..]),
        (data[ExtendedTimeAt] << ExtendedTimeShift) | ReadUInt24(data[TimeAt..]),
        (data[0] & FilterFlag) != 0);

    /// <summary>Reads a big-endian unsigned 24-bit number.</summary>
    /// <param name="data">The three bytes.</param>
    /// <returns>The number.</returns>
    internal static int ReadUInt24(ReadOnlySpan<byte> data)
    {
        const int LowByteAt = sizeof(ushort);
        const int ByteBits = 8;
        return (BinaryPrimitives.ReadUInt16BigEndian(data) << ByteBits) | data[LowByteAt];
    }
}
