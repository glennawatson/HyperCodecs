// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.ProRes;

/// <summary>Writes the version-0 frame and picture headers from SMPTE RDD 36 §§5.1 and 5.2.</summary>
internal static class ProResFrameHeaders
{
    /// <summary>The frame size and four-character frame identifier.</summary>
    internal const int FramePrefixBytes = sizeof(uint) * 2;

    /// <summary>The frame header length with neither quantization matrix.</summary>
    internal const ushort FrameHeaderBytes = 20;

    /// <summary>The picture header length.</summary>
    internal const byte PictureHeaderBytes = 8;

    /// <summary>The slice table begins after the frame and picture headers.</summary>
    internal const int SliceTableOffset = FramePrefixBytes + FrameHeaderBytes + PictureHeaderBytes;

    /// <summary>The bit positions of a five-bit header size field.</summary>
    internal const int HeaderSizeShift = 3;

    /// <summary>The offset of the encoder identifier in the frame header.</summary>
    private const int EncoderOffset = 4;

    /// <summary>The offset of the display width in the frame header.</summary>
    private const int WidthOffset = 8;

    /// <summary>The offset of the display height in the frame header.</summary>
    private const int HeightOffset = 10;

    /// <summary>The offset of chroma format and interlace mode in the frame header.</summary>
    private const int FormatOffset = 12;

    /// <summary>The 4:2:2 chroma format, with progressive interlace mode.</summary>
    private const byte Progressive422 = 0x80;

    /// <summary>The offset of pixel aspect ratio and frame rate in the frame header.</summary>
    private const int AspectRatioOffset = 13;

    /// <summary>Square pixels and unspecified frame rate.</summary>
    private const byte SquarePixels = 0x10;

    /// <summary>The offset of the first of three colour metadata bytes in the frame header.</summary>
    private const int ColorOffset = 14;

    /// <summary>The number of colour metadata bytes in the frame header.</summary>
    private const int ColorBytes = 3;

    /// <summary>The BT.709 value in each of RDD 36 Tables 5, 6 and 7.</summary>
    private const byte Bt709 = 1;

    /// <summary>The offset of the deprecated slice count in the picture header.</summary>
    private const int SliceCountOffset = 5;

    /// <summary>The offset of the desired slice size in the picture header.</summary>
    private const int SliceWidthOffset = 7;

    /// <summary>The bit shift of the desired slice size in the picture header.</summary>
    private const int SliceWidthShift = 4;

    /// <summary>Fills all fixed headers immediately before publishing the frame.</summary>
    /// <param name="frame">The exact coded frame, including its reserved header bytes.</param>
    /// <param name="options">The display dimensions.</param>
    /// <param name="sliceCount">The number of slices in the picture.</param>
    internal static void Write(Span<byte> frame, ProResEncodingOptions options, int sliceCount)
    {
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)frame.Length);
        "icpf"u8.CopyTo(frame[sizeof(uint)..]);
        WriteFrameHeader(frame.Slice(FramePrefixBytes, FrameHeaderBytes), options);
        WritePictureHeader(frame[(FramePrefixBytes + FrameHeaderBytes)..], sliceCount);
    }

    /// <summary>Writes the version, dimensions and colour information.</summary>
    /// <param name="header">The exact frame header bytes.</param>
    /// <param name="options">The display dimensions.</param>
    private static void WriteFrameHeader(Span<byte> header, ProResEncodingOptions options)
    {
        header.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(header, FrameHeaderBytes);
        "hypc"u8.CopyTo(header[EncoderOffset..]);
        BinaryPrimitives.WriteUInt16BigEndian(header[WidthOffset..], (ushort)options.Width);
        BinaryPrimitives.WriteUInt16BigEndian(header[HeightOffset..], (ushort)options.Height);
        header[FormatOffset] = Progressive422;
        header[AspectRatioOffset] = SquarePixels;
        header.Slice(ColorOffset, ColorBytes).Fill(Bt709);
    }

    /// <summary>Writes the progressive picture header and its full length.</summary>
    /// <param name="picture">The complete picture, including the header and all slices.</param>
    /// <param name="sliceCount">The number of slices in the picture.</param>
    private static void WritePictureHeader(Span<byte> picture, int sliceCount)
    {
        picture[0] = PictureHeaderBytes << HeaderSizeShift;
        BinaryPrimitives.WriteUInt32BigEndian(picture[1..], (uint)picture.Length);
        var legacySliceCount = sliceCount <= ushort.MaxValue ? (ushort)sliceCount : (ushort)0;
        BinaryPrimitives.WriteUInt16BigEndian(picture[SliceCountOffset..], legacySliceCount);
        picture[SliceWidthOffset] = ProResPictureLayout.DesiredSliceLog2 << SliceWidthShift;
    }
}
