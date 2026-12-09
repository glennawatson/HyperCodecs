// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Flac;

namespace HyperCodecs.Tests;

/// <summary>Builds FLAC files with tags, seek tables and damage in front of or between the frames.</summary>
internal static class FlacContainerFiles
{
    /// <summary>Where the first block's content ends in an encoder file: the marker, the block header and the stream information.</summary>
    internal const int InformationEnd = 42;

    /// <summary>The rate of the files.</summary>
    private const int Rate = 44_100;

    /// <summary>The channels of the files.</summary>
    private const int Channels = 2;

    /// <summary>The bits of the files.</summary>
    private const int Depth = 16;

    /// <summary>The bytes of a seek point.</summary>
    private const int PointLength = 18;

    /// <summary>The bytes of a seek point sample.</summary>
    private const int PointHalf = 8;

    /// <summary>The offset of the first block's header.</summary>
    private const int FirstBlockHeader = 4;

    /// <summary>The offset of the byte that holds the top bits of the total sample count.</summary>
    private const int TotalHigh = 21;

    /// <summary>The last bytes of the total sample count.</summary>
    private const int TotalLength = 4;

    /// <summary>The type of a seek table block.</summary>
    private const byte SeekTableType = 3;

    /// <summary>The flag that marks the last metadata block.</summary>
    private const byte LastBlock = 0x80;

    /// <summary>The mask that keeps the bits of the total sample count that share a byte with the bits of the rate.</summary>
    private const byte KeepHigh = 0xF0;

    /// <summary>The bytes of an ID3 tag header.</summary>
    private const int TagHeader = 10;

    /// <summary>The offset of the size in an ID3 tag header.</summary>
    private const int TagSize = 6;

    /// <summary>The bits of each byte of a size in an ID3 tag header.</summary>
    private const int TagSizeBits = 7;

    /// <summary>The mask of a size byte in an ID3 tag header.</summary>
    private const int TagSizeMask = 0x7F;

    /// <summary>The bytes of the size in an ID3 tag header.</summary>
    private const int TagSizeBytes = 4;

    /// <summary>The bits in two bytes.</summary>
    private const int TwoBytes = 16;

    /// <summary>The bits in a byte.</summary>
    private const int OneByte = 8;

    /// <summary>The offset of the last byte of the length of a metadata block.</summary>
    private const int LastLengthByte = 3;

    /// <summary>The offset of the length of a metadata block.</summary>
    private const int LengthOffset = 1;

    /// <summary>Encodes a signal to a FLAC file.</summary>
    /// <param name="frames">The samples per channel.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>The file.</returns>
    internal static byte[] Encode(int frames, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        FlacEncoder.Encode(FlacEncoderInput.Tone(frames, Channels, Depth), Rate, Channels, Depth, destination, cancellationToken);
        return destination.WrittenSpan.ToArray();
    }

    /// <summary>Opens bytes as a file.</summary>
    /// <param name="file">The bytes.</param>
    /// <returns>The container, or <see langword="null"/> when it is not FLAC.</returns>
    internal static MediaContainer? Open(byte[] file) => MediaContainers.Open(new MemoryStream(file));

    /// <summary>Reads every frame of a file.</summary>
    /// <param name="file">The bytes.</param>
    /// <returns>The number of packets, or -1 when the file did not open.</returns>
    internal static int CountPackets(byte[] file)
    {
        using var container = Open(file);
        if (container is null)
        {
            return -1;
        }

        var packet = new MediaPacket();
        var count = 0;
        while (container.ReadPacket(packet))
        {
            count++;
        }

        return count;
    }

    /// <summary>Finds where each frame of a file starts.</summary>
    /// <param name="file">The bytes of an encoder file.</param>
    /// <returns>The offsets from the first byte of the file.</returns>
    internal static List<int> FrameOffsets(byte[] file)
    {
        using var container = Required.Value(Open(file));
        var packet = new MediaPacket();
        var offsets = new List<int>();
        var offset = InformationEnd;
        while (container.ReadPacket(packet))
        {
            offsets.Add(offset);
            offset += packet.Length;
        }

        return offsets;
    }

    /// <summary>Gets the time of each frame of a file.</summary>
    /// <param name="file">The bytes.</param>
    /// <returns>The times in seconds.</returns>
    internal static List<double> FrameTimes(byte[] file)
    {
        using var container = Required.Value(Open(file));
        var packet = new MediaPacket();
        var times = new List<double>();
        while (container.ReadPacket(packet))
        {
            times.Add(packet.Time);
        }

        return times;
    }

    /// <summary>Puts a seek table block after the stream information.</summary>
    /// <param name="file">The bytes of an encoder file.</param>
    /// <param name="points">The points: a first sample and an offset from the first frame each.</param>
    /// <param name="extra">Bytes that follow the last whole point inside the block.</param>
    /// <returns>The new file.</returns>
    internal static byte[] WithSeekTable(byte[] file, IReadOnlyList<(ulong Sample, ulong Offset)> points, int extra)
    {
        var length = (points.Count * PointLength) + extra;
        var block = new byte[FirstBlockHeader + length];
        block[0] = SeekTableType | LastBlock;
        block[LengthOffset] = (byte)(length >> TwoBytes);
        block[LengthOffset + 1] = (byte)(length >> OneByte);
        block[LastLengthByte] = (byte)length;
        for (var index = 0; index < points.Count; index++)
        {
            var at = FirstBlockHeader + (index * PointLength);
            BinaryPrimitives.WriteUInt64BigEndian(block.AsSpan(at), points[index].Sample);
            BinaryPrimitives.WriteUInt64BigEndian(block.AsSpan(at + PointHalf), points[index].Offset);
        }

        var result = Insert(file, InformationEnd, block);
        result[FirstBlockHeader] &= unchecked((byte)~LastBlock);
        return result;
    }

    /// <summary>Puts an ID3 tag in front of the file.</summary>
    /// <param name="file">The bytes.</param>
    /// <param name="size">The bytes of the tag after its header.</param>
    /// <returns>The new file.</returns>
    internal static byte[] WithTag(byte[] file, int size)
    {
        var tag = new byte[TagHeader + size];
        tag[0] = (byte)'I';
        tag[1] = (byte)'D';
        tag[2] = (byte)'3';
        for (var index = 0; index < TagSizeBytes; index++)
        {
            tag[TagSize + index] = (byte)((size >> (TagSizeBits * (TagSizeBytes - 1 - index))) & TagSizeMask);
        }

        return Insert(file, 0, tag);
    }

    /// <summary>Sets the total sample count of the stream information to unknown.</summary>
    /// <param name="file">The bytes of an encoder file.</param>
    /// <returns>The new file.</returns>
    internal static byte[] WithoutTotal(byte[] file)
    {
        var result = file.ToArray();
        result[TotalHigh] &= KeepHigh;
        result.AsSpan(TotalHigh + 1, TotalLength).Clear();
        return result;
    }

    /// <summary>Puts bytes into a file.</summary>
    /// <param name="file">The bytes.</param>
    /// <param name="at">Where the new bytes go.</param>
    /// <param name="extra">The new bytes.</param>
    /// <returns>The new file.</returns>
    internal static byte[] Insert(byte[] file, int at, byte[] extra)
    {
        var result = new byte[file.Length + extra.Length];
        file.AsSpan(0, at).CopyTo(result);
        extra.CopyTo(result, at);
        file.AsSpan(at).CopyTo(result.AsSpan(at + extra.Length));
        return result;
    }

    /// <summary>Makes bytes that hold sync-like bytes but no frame.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Junk(int length)
    {
        const byte Sync = 0xFF;
        const byte Following = 0xF8;
        const int Period = 7;
        var junk = new byte[length];
        for (var index = 0; index < length; index++)
        {
            junk[index] = (byte)index;
        }

        for (var at = 0; at < length - 1; at += Period)
        {
            junk[at] = Sync;
            junk[at + 1] = Following;
        }

        return junk;
    }
}
