// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.OpenExr;

/// <summary>Writes the required attributes of an uncompressed, single-part scanline image.</summary>
internal static class OpenExrEncoderHeader
{
    /// <summary>The writer reservation for the fixed header.</summary>
    internal const int Capacity = 512;

    /// <summary>The pixel type offset after the one-byte channel name and its terminator.</summary>
    private const int ChannelTypeOffset = 2;

    /// <summary>The sampling offset after the pixel type, pLinear and reserved bytes.</summary>
    private const int ChannelSamplingOffset = ChannelTypeOffset + (2 * sizeof(int));

    /// <summary>The encoded length of one channel entry with a one-byte name.</summary>
    private const int ChannelBytes = ChannelSamplingOffset + (2 * sizeof(int));

    /// <summary>The channel list encoding including its final null byte.</summary>
    private const int ChannelListBytes = (ImageSize.PixelBytes * ChannelBytes) + 1;

    /// <summary>The encoded length of the inclusive two-dimensional window.</summary>
    private const int WindowBytes = sizeof(int) * 4;

    /// <summary>The offset of the maximum x coordinate in the window.</summary>
    private const int MaximumXOffset = sizeof(int) * 2;

    /// <summary>The offset of the maximum y coordinate in the window.</summary>
    private const int MaximumYOffset = sizeof(int) * 3;

    /// <summary>Writes the header ending in the attribute terminator.</summary>
    /// <param name="size">The data and display window extent.</param>
    /// <param name="destination">The writer receiving the header.</param>
    /// <returns>The exact header length and offset-table position.</returns>
    internal static int Write(ImageSize size, IBufferWriter<byte> destination)
    {
        var header = destination.GetSpan(Capacity);
        BinaryPrimitives.WriteUInt32LittleEndian(header, OpenExrHeader.Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(header[sizeof(uint)..], OpenExrHeader.Version);
        var offset = sizeof(ulong);

        Span<byte> channels = stackalloc byte[ChannelListBytes];
        WriteChannels(channels);
        offset += WriteAttribute(header[offset..], "channels"u8, "chlist"u8, channels);
        offset += WriteAttribute(header[offset..], "compression"u8, "compression"u8, [(byte)OpenExrCompression.None]);

        Span<byte> window = stackalloc byte[WindowBytes];
        window.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(window[MaximumXOffset..], size.Width - 1);
        BinaryPrimitives.WriteInt32LittleEndian(window[MaximumYOffset..], size.Height - 1);
        offset += WriteAttribute(header[offset..], "dataWindow"u8, "box2i"u8, window);
        offset += WriteAttribute(header[offset..], "displayWindow"u8, "box2i"u8, window);
        offset += WriteAttribute(header[offset..], "lineOrder"u8, "lineOrder"u8, [0]);

        Span<byte> one = stackalloc byte[sizeof(float)];
        BinaryPrimitives.WriteSingleLittleEndian(one, 1);
        Span<byte> center = stackalloc byte[sizeof(double)];
        center.Clear();
        offset += WriteAttribute(header[offset..], "pixelAspectRatio"u8, "float"u8, one);
        offset += WriteAttribute(header[offset..], "screenWindowCenter"u8, "v2f"u8, center);
        offset += WriteAttribute(header[offset..], "screenWindowWidth"u8, "float"u8, one);
        header[offset] = 0;
        destination.Advance(offset + 1);
        return offset + 1;
    }

    /// <summary>Writes the four unlayered channels in alphabetical order with full sampling.</summary>
    /// <param name="destination">The reserved channel-list payload.</param>
    private static void WriteChannels(Span<byte> destination)
    {
        destination.Clear();
        foreach (var name in "ABGR"u8)
        {
            destination[0] = name;
            BinaryPrimitives.WriteInt32LittleEndian(destination[ChannelTypeOffset..], (int)OpenExrSampleType.Float);
            BinaryPrimitives.WriteInt32LittleEndian(destination[ChannelSamplingOffset..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(destination[(ChannelSamplingOffset + sizeof(int))..], 1);
            destination = destination[ChannelBytes..];
        }
    }

    /// <summary>Writes an attribute's terminated names, length and payload.</summary>
    /// <param name="destination">The header span starting at the next attribute.</param>
    /// <param name="name">The attribute name without its terminator.</param>
    /// <param name="type">The attribute type without its terminator.</param>
    /// <param name="value">The attribute payload.</param>
    /// <returns>The encoded byte length of the attribute.</returns>
    private static int WriteAttribute(Span<byte> destination, ReadOnlySpan<byte> name, ReadOnlySpan<byte> type, ReadOnlySpan<byte> value)
    {
        name.CopyTo(destination);
        destination[name.Length] = 0;
        var typeStart = name.Length + 1;
        type.CopyTo(destination[typeStart..]);
        var typeEnd = typeStart + type.Length;
        destination[typeEnd] = 0;
        var sizeStart = typeEnd + 1;
        BinaryPrimitives.WriteInt32LittleEndian(destination[sizeStart..], value.Length);
        var valueStart = sizeStart + sizeof(int);
        value.CopyTo(destination[valueStart..]);
        return valueStart + value.Length;
    }
}
