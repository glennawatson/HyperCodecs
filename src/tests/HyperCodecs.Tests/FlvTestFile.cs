// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Builds Flash Video files in memory, following Adobe's Video File Format Specification version 10.1, Annex E.</summary>
internal sealed class FlvTestFile
{
    /// <summary>The tag type of audio data.</summary>
    internal const int AudioType = 8;

    /// <summary>The tag type of video data.</summary>
    internal const int VideoType = 9;

    /// <summary>The tag type of script data.</summary>
    internal const int ScriptType = 18;

    /// <summary>The bytes of the version 1 file header.</summary>
    private const int HeaderBytes = 9;

    /// <summary>The bytes of a tag header.</summary>
    private const int TagHeaderBytes = 11;

    /// <summary>The bit that marks a filtered tag.</summary>
    private const int FilterFlag = 0x20;

    /// <summary>The bytes written so far.</summary>
    private readonly MemoryStream _bytes = new();

    /// <summary>Initializes a new instance of the <see cref="FlvTestFile"/> class with a version 1 header.</summary>
    internal FlvTestFile()
        : this(1, HeaderBytes)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FlvTestFile"/> class.</summary>
    /// <param name="version">The version byte.</param>
    /// <param name="dataOffset">The header length the header states; the gap after the 9 header bytes is written as zeros.</param>
    internal FlvTestFile(byte version, uint dataOffset)
    {
        const int DataOffsetAt = 5;
        const byte AudioAndVideoFlags = 0b101;
        Span<byte> header = [(byte)'F', (byte)'L', (byte)'V', version, AudioAndVideoFlags, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt32BigEndian(header[DataOffsetAt..], dataOffset);
        _bytes.Write(header);
        _bytes.Write(new byte[Math.Max(0, (int)dataOffset - HeaderBytes)]);
        WriteUInt32(0);
    }

    /// <summary>Adds a tag and its back-pointer.</summary>
    /// <param name="type">The tag type.</param>
    /// <param name="time">The time in milliseconds, including the extended byte.</param>
    /// <param name="data">The tag data.</param>
    /// <returns>This builder.</returns>
    internal FlvTestFile Tag(int type, int time, ReadOnlySpan<byte> data) => Tag(type, time, data, false);

    /// <summary>Adds a tag and its back-pointer.</summary>
    /// <param name="type">The tag type.</param>
    /// <param name="time">The time in milliseconds, including the extended byte.</param>
    /// <param name="data">The tag data.</param>
    /// <param name="filtered">Whether the tag is marked as needing pre-processing.</param>
    /// <returns>This builder.</returns>
    internal FlvTestFile Tag(int type, int time, ReadOnlySpan<byte> data, bool filtered)
    {
        const int TimeTopShift = 24;
        const int TimeAt = 4;
        const int ExtendedTimeAt = 7;
        Span<byte> header = stackalloc byte[TagHeaderBytes];
        header[0] = (byte)(type | (filtered ? FilterFlag : 0));
        WriteUInt24(header[1..], data.Length);
        WriteUInt24(header[TimeAt..], time & 0xFF_FFFF);
        header[ExtendedTimeAt] = (byte)(time >> TimeTopShift);
        _bytes.Write(header);
        _bytes.Write(data);
        WriteUInt32((uint)(TagHeaderBytes + data.Length));
        return this;
    }

    /// <summary>Adds raw bytes, such as a cut-off tag.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>This builder.</returns>
    internal FlvTestFile Raw(ReadOnlySpan<byte> data)
    {
        _bytes.Write(data);
        return this;
    }

    /// <summary>Gets the file.</summary>
    /// <returns>A copy of the bytes.</returns>
    internal byte[] ToArray() => _bytes.ToArray();

    /// <summary>Opens the file through the public probe.</summary>
    /// <returns>The container, or null when it is not recognized.</returns>
    internal MediaContainer? Open() => MediaContainers.Open(new MemoryStream(ToArray(), writable: false));

    /// <summary>Writes a big-endian 24-bit number.</summary>
    /// <param name="destination">The three bytes.</param>
    /// <param name="value">The number.</param>
    private static void WriteUInt24(Span<byte> destination, int value)
    {
        const int ByteBits = 8;
        destination[0] = (byte)(value >> (ByteBits + ByteBits));
        destination[1] = (byte)(value >> ByteBits);
        destination[2] = (byte)value;
    }

    /// <summary>Writes a big-endian 32-bit number.</summary>
    /// <param name="value">The number.</param>
    private void WriteUInt32(uint value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        _bytes.Write(bytes);
    }
}
