// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Video.Vp8;

/// <summary>RFC 6386 §9.1 fields that bound the compressed frame data.</summary>
/// <param name="Key">Whether the frame resets the reference and entropy state.</param>
/// <param name="Show">Whether to emit the reconstructed picture.</param>
/// <param name="Version">The VP8 reconstruction version.</param>
/// <param name="Prefix">The length of the uncompressed header.</param>
/// <param name="ControlBytes">The length of the boolean-coded control partition.</param>
internal readonly record struct Vp8VideoTag(bool Key, bool Show, int Version, int Prefix, int ControlBytes)
{
    /// <summary>The upper bound of either coded dimension.</summary>
    internal const int MaximumDimension = 0x3FFF;

    /// <summary>The byte length of the uncompressed frame tag.</summary>
    private const int TagBytes = 3;

    /// <summary>The byte length of a keyframe's uncompressed prefix.</summary>
    private const int KeyBytes = 10;

    /// <summary>The byte offset of the keyframe width and horizontal scale.</summary>
    private const int WidthOffset = 6;

    /// <summary>The byte offset of the keyframe height and vertical scale.</summary>
    private const int HeightOffset = 8;

    /// <summary>The first bit of the control partition length.</summary>
    private const int PartitionShift = 5;

    /// <summary>The highest defined VP8 version.</summary>
    private const int MaximumVersion = 3;

    /// <summary>The frame tag flag that schedules an output picture.</summary>
    private const int ShowMask = 0x10;

    /// <summary>The bit mask for the version after shifting the frame tag.</summary>
    private const int VersionMask = 0x07;

    /// <summary>The number of bits in one serialized byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Validates the tag, the keyframe dimensions and the first partition boundary.</summary>
    /// <param name="data">The compressed packet.</param>
    /// <param name="width">The coded track width.</param>
    /// <param name="height">The coded track height.</param>
    /// <returns>The bounded packet layout.</returns>
    /// <exception cref="InvalidDataException">The packet does not contain a valid VP8 header.</exception>
    internal static Vp8VideoTag Read(ReadOnlySpan<byte> data, int width, int height)
    {
        if (data.Length < TagBytes)
        {
            throw new InvalidDataException("Truncated VP8 frame tag.");
        }

        var tag = ReadUInt24(data);
        var key = (tag & 1) == 0;
        var version = (tag >> 1) & VersionMask;
        var prefix = key ? KeyBytes : TagBytes;
        var controlBytes = tag >> PartitionShift;
        if (version > MaximumVersion || controlBytes < sizeof(ushort) || controlBytes > data.Length - prefix)
        {
            throw new InvalidDataException("Invalid VP8 version or control partition length.");
        }

        if (key)
        {
            ValidateKeyframe(data, width, height);
        }

        return new(key, (tag & ShowMask) != 0, version, prefix, controlBytes);
    }

    /// <summary>Reads the packet's little-endian 24-bit field.</summary>
    /// <param name="data">At least three input bytes.</param>
    /// <returns>The unsigned field value.</returns>
    internal static int ReadUInt24(ReadOnlySpan<byte> data) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data) | (data[TagBytes - 1] << (sizeof(ushort) * ByteBits));

    /// <summary>Validates the keyframe marker and coded dimensions.</summary>
    /// <param name="data">The bounded input packet or partition bytes.</param>
    /// <param name="width">The visible luma width.</param>
    /// <param name="height">The visible luma height.</param>
    /// <exception cref="InvalidDataException">The keyframe marker or coded dimensions are invalid.</exception>
    private static void ValidateKeyframe(ReadOnlySpan<byte> data, int width, int height)
    {
        ReadOnlySpan<byte> sync = [0x9D, 0x01, 0x2A];
        if (!data.Slice(TagBytes, sync.Length).SequenceEqual(sync))
        {
            throw new InvalidDataException("Invalid VP8 keyframe start code.");
        }

        var codedWidth = BinaryPrimitives.ReadUInt16LittleEndian(data[WidthOffset..]) & MaximumDimension;
        var codedHeight = BinaryPrimitives.ReadUInt16LittleEndian(data[HeightOffset..]) & MaximumDimension;
        if (codedWidth != width || codedHeight != height)
        {
            throw new InvalidDataException("VP8 coded picture dimensions differ from the track dimensions.");
        }
    }
}
