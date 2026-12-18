// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Writes the T.87 markers for an eight-bit interchange image.</summary>
internal static class JpegLsEncoderMarkers
{
    /// <summary>The sample depth in the frame header.</summary>
    internal const int Precision = 8;

    /// <summary>The number of bytes occupied by a marker code and its prefix.</summary>
    private const int MarkerBytes = sizeof(ushort);

    /// <summary>The number of bytes occupied by the marker code and its length.</summary>
    private const int PrefixBytes = MarkerBytes + sizeof(ushort);

    /// <summary>The frame height offset after the precision byte.</summary>
    private const int HeightOffset = 1;

    /// <summary>The frame width offset after the height field.</summary>
    private const int WidthOffset = HeightOffset + sizeof(ushort);

    /// <summary>The frame component count offset after the width field.</summary>
    private const int FrameCountOffset = WidthOffset + sizeof(ushort);

    /// <summary>The bytes before the component descriptors of the frame header.</summary>
    private const int FrameFields = FrameCountOffset + 1;

    /// <summary>The number of bytes used to describe a frame component.</summary>
    private const int FrameComponentBytes = 3;

    /// <summary>The number of bytes used to select one component in a scan.</summary>
    private const int ScanComponentBytes = 2;

    /// <summary>The number of coding parameter bytes that follow the scan selectors.</summary>
    private const int ScanParameterBytes = 3;

    /// <summary>The offset of the reserved field in a frame component descriptor.</summary>
    private const int ReservedOffset = FrameComponentBytes - 1;

    /// <summary>The sampling factors for a full-resolution component.</summary>
    private const byte UnitSampling = 0x11;

    /// <summary>Starts an interchange image with one gray or three RGB components.</summary>
    /// <param name="destination">The output at the start of the image.</param>
    /// <param name="size">The validated nonzero dimensions.</param>
    /// <param name="components">The number of full-resolution components.</param>
    internal static void WriteFrame(IBufferWriter<byte> destination, ImageSize size, int components)
    {
        WriteMarker(destination, JpegLsMarkers.StartOfImage);
        var length = PrefixBytes + FrameFields + (components * FrameComponentBytes);
        var buffer = destination.GetSpan(length)[..length];
        WritePrefix(buffer, JpegLsMarkers.Frame, length);

        var payload = buffer[PrefixBytes..];
        payload[0] = Precision;
        BinaryPrimitives.WriteUInt16BigEndian(payload[HeightOffset..], (ushort)size.Height);
        BinaryPrimitives.WriteUInt16BigEndian(payload[WidthOffset..], (ushort)size.Width);
        payload[FrameCountOffset] = (byte)components;
        WriteFrameComponents(payload[FrameFields..], components);
        destination.Advance(length);
    }

    /// <summary>Begins a scan without a point transform or sample mapping table.</summary>
    /// <param name="destination">The output immediately before this scan.</param>
    /// <param name="firstComponent">The zero-based position of the first component in the frame.</param>
    /// <param name="components">The number of components in the scan.</param>
    /// <param name="interleave">The component order within the scan.</param>
    internal static void WriteScan(IBufferWriter<byte> destination, int firstComponent, int components, JpegLsInterleave interleave)
    {
        var length = PrefixBytes + 1 + (components * ScanComponentBytes) + ScanParameterBytes;
        var buffer = destination.GetSpan(length)[..length];
        WritePrefix(buffer, JpegLsMarkers.Scan, length);

        var payload = buffer[PrefixBytes..];
        payload[0] = (byte)components;
        var fields = payload[1..];
        for (var component = 0; component < components; component++)
        {
            var selector = fields[(component * ScanComponentBytes)..];
            selector[0] = (byte)(firstComponent + component + 1);
            selector[1] = 0;
        }

        var parameters = fields[^ScanParameterBytes..];
        parameters[0] = 0;
        parameters[1] = (byte)interleave;
        parameters[^1] = 0;
        destination.Advance(length);
    }

    /// <summary>Writes a standalone image delimiter.</summary>
    /// <param name="destination">The output that receives the marker.</param>
    /// <param name="marker">The marker code without its FF prefix.</param>
    internal static void WriteMarker(IBufferWriter<byte> destination, byte marker)
    {
        var buffer = destination.GetSpan(MarkerBytes);
        buffer[0] = JpegLsMarkers.Prefix;
        buffer[1] = marker;
        destination.Advance(MarkerBytes);
    }

    /// <summary>Writes the frame's component order and unit sampling factors.</summary>
    /// <param name="payload">The frame component descriptors.</param>
    /// <param name="components">The number of descriptors.</param>
    private static void WriteFrameComponents(Span<byte> payload, int components)
    {
        for (var index = 0; index < components; index++)
        {
            var descriptor = payload[(index * FrameComponentBytes)..];
            descriptor[0] = (byte)(index + 1);
            descriptor[1] = UnitSampling;
            descriptor[ReservedOffset] = 0;
        }
    }

    /// <summary>Writes the marker and length, excluding the marker from the length field.</summary>
    /// <param name="buffer">The space for the complete segment.</param>
    /// <param name="marker">The marker code without its FF prefix.</param>
    /// <param name="length">The segment length including the marker.</param>
    private static void WritePrefix(Span<byte> buffer, byte marker, int length)
    {
        buffer[0] = JpegLsMarkers.Prefix;
        buffer[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(buffer[MarkerBytes..], (ushort)(length - MarkerBytes));
    }
}
