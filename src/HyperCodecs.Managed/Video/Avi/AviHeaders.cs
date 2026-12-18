// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Video.Avi;

/// <summary>Writes the RIFF form and the AVI main, stream and bitmap information headers.</summary>
internal static class AviHeaders
{
    /// <summary>The byte count of a chunk's FourCC and length fields.</summary>
    internal const int ChunkHeaderLength = sizeof(uint) + sizeof(uint);

    /// <summary>The total number of bytes preceding the first video chunk.</summary>
    internal const int Length = ListHeaderLength + HeaderListLength + ListHeaderLength;

    /// <summary>The byte count of a list header, including its type.</summary>
    private const int ListHeaderLength = ChunkHeaderLength + sizeof(uint);

    /// <summary>The byte count of the complete hdrl list.</summary>
    private const int HeaderListLength = ListHeaderLength + ChunkHeaderLength + MainHeaderLength + StreamListLength;

    /// <summary>The byte count of the complete strl list.</summary>
    private const int StreamListLength = ListHeaderLength + ChunkHeaderLength + StreamHeaderLength + ChunkHeaderLength + BitmapHeaderLength;

    /// <summary>The AVIMAINHEADER payload size.</summary>
    private const int MainHeaderLength = 56;

    /// <summary>The on-disk AVISTREAMHEADER payload size with signed 16-bit rectangle members.</summary>
    private const int StreamHeaderLength = 56;

    /// <summary>The BITMAPINFOHEADER payload size without a palette.</summary>
    private const int BitmapHeaderLength = 40;

    /// <summary>The file-header flag marking an AVI 1.0 index.</summary>
    private const uint HasIndex = 0x00000010;

    /// <summary>The number of bits per RGB32 pixel.</summary>
    private const ushort BitsPerPixel = 32;

    /// <summary>The offset of dwFlags in an AVIMAINHEADER payload.</summary>
    private const int MainFlagsField = 12;

    /// <summary>The offset of dwTotalFrames in an AVIMAINHEADER payload.</summary>
    private const int MainFramesField = 16;

    /// <summary>The offset of dwStreams in an AVIMAINHEADER payload.</summary>
    private const int MainStreamsField = 24;

    /// <summary>The offset of dwSuggestedBufferSize in an AVIMAINHEADER payload.</summary>
    private const int MainBufferField = 28;

    /// <summary>The offset of dwWidth in an AVIMAINHEADER payload.</summary>
    private const int MainWidthField = 32;

    /// <summary>The offset of dwHeight in an AVIMAINHEADER payload.</summary>
    private const int MainHeightField = 36;

    /// <summary>The offset of dwScale in an AVISTREAMHEADER payload.</summary>
    private const int StreamScaleField = 20;

    /// <summary>The offset of dwRate in an AVISTREAMHEADER payload.</summary>
    private const int StreamRateField = 24;

    /// <summary>The offset of dwLength in an AVISTREAMHEADER payload.</summary>
    private const int StreamLengthField = 32;

    /// <summary>The offset of dwSuggestedBufferSize in an AVISTREAMHEADER payload.</summary>
    private const int StreamBufferField = 36;

    /// <summary>The offset of dwQuality in an AVISTREAMHEADER payload.</summary>
    private const int StreamQualityField = 40;

    /// <summary>The offset of rcFrame.right in an AVISTREAMHEADER payload.</summary>
    private const int StreamRightField = 52;

    /// <summary>The offset of rcFrame.bottom in an AVISTREAMHEADER payload.</summary>
    private const int StreamBottomField = 54;

    /// <summary>The offset of biHeight in a BITMAPINFOHEADER payload.</summary>
    private const int BitmapHeightField = 8;

    /// <summary>The offset of biPlanes in a BITMAPINFOHEADER payload.</summary>
    private const int BitmapPlanesField = 12;

    /// <summary>The offset of biBitCount in a BITMAPINFOHEADER payload.</summary>
    private const int BitmapDepthField = 14;

    /// <summary>The offset of biSizeImage in a BITMAPINFOHEADER payload.</summary>
    private const int BitmapSizeField = 20;

    /// <summary>Writes the AVI file prefix through the movi list type.</summary>
    /// <param name="layout">The validated file layout.</param>
    /// <param name="destination">The writer at the start of the AVI file.</param>
    internal static void Write(in AviLayout layout, IBufferWriter<byte> destination)
    {
        // Microsoft AVI RIFF File Reference, RIFF File Format and AVI RIFF Form.
        var header = destination.GetSpan(Length)[..Length];
        header.Clear();
        WriteChunkHeader(header, "RIFF"u8, layout.RiffLength);
        "AVI "u8.CopyTo(header[ChunkHeaderLength..]);

        var lists = header[ListHeaderLength..];
        WriteListHeader(lists, "hdrl"u8, HeaderListLength - ChunkHeaderLength);
        WriteMainHeader(lists[ListHeaderLength..], layout);
        WriteStreamList(lists[(ListHeaderLength + ChunkHeaderLength + MainHeaderLength)..], layout);
        WriteListHeader(lists[HeaderListLength..], "movi"u8, layout.MoviLength);
        destination.Advance(Length);
    }

    /// <summary>Writes a RIFF chunk's FourCC and payload length.</summary>
    /// <param name="header">The output at the chunk boundary.</param>
    /// <param name="identifier">The chunk's FourCC.</param>
    /// <param name="length">The payload size without the chunk header.</param>
    internal static void WriteChunkHeader(Span<byte> header, ReadOnlySpan<byte> identifier, uint length)
    {
        identifier.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[sizeof(uint)..], length);
    }

    /// <summary>Writes the LIST chunk header and list type.</summary>
    /// <param name="header">The output at the list boundary.</param>
    /// <param name="type">The list's FourCC type.</param>
    /// <param name="length">The list size including its type but not its chunk header.</param>
    private static void WriteListHeader(Span<byte> header, ReadOnlySpan<byte> type, uint length)
    {
        WriteChunkHeader(header, "LIST"u8, length);
        type.CopyTo(header[ChunkHeaderLength..]);
    }

    /// <summary>Writes the global AVI timing and geometry fields.</summary>
    /// <param name="header">The cleared output at the main header chunk boundary.</param>
    /// <param name="layout">The validated file layout.</param>
    private static void WriteMainHeader(Span<byte> header, in AviLayout layout)
    {
        // Microsoft AVIMAINHEADER, Members: reserved data and the initial frame are zero.
        WriteChunkHeader(header, "avih"u8, MainHeaderLength);
        var fields = header[ChunkHeaderLength..];
        BinaryPrimitives.WriteUInt32LittleEndian(fields, layout.MicrosecondsPerFrame);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[sizeof(uint)..], layout.MaximumBytesPerSecond);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[MainFlagsField..], HasIndex);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[MainFramesField..], (uint)layout.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[MainStreamsField..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[MainBufferField..], layout.FrameBytes);
        BinaryPrimitives.WriteInt32LittleEndian(fields[MainWidthField..], layout.Size.Width);
        BinaryPrimitives.WriteInt32LittleEndian(fields[MainHeightField..], layout.Size.Height);
    }

    /// <summary>Writes the video stream's strl list with a stream header and bitmap format chunk.</summary>
    /// <param name="header">The cleared output at the list boundary.</param>
    /// <param name="layout">The validated file layout.</param>
    private static void WriteStreamList(Span<byte> header, in AviLayout layout)
    {
        WriteListHeader(header, "strl"u8, StreamListLength - ChunkHeaderLength);
        WriteStreamHeader(header[ListHeaderLength..], layout);
        WriteBitmapHeader(header[(ListHeaderLength + ChunkHeaderLength + StreamHeaderLength)..], layout);
    }

    /// <summary>Writes the video stream's exact frame rate and display rectangle.</summary>
    /// <param name="header">The cleared output at the stream header chunk boundary.</param>
    /// <param name="layout">The validated file layout.</param>
    private static void WriteStreamHeader(Span<byte> header, in AviLayout layout)
    {
        // Microsoft DirectShow 9 AVISTREAMHEADER: the on-disk rcFrame members are signed shorts.
        // https://learn.microsoft.com/en-us/previous-versions/ms779638(v=vs.85)
        WriteChunkHeader(header, "strh"u8, StreamHeaderLength);
        var fields = header[ChunkHeaderLength..];
        "vids"u8.CopyTo(fields);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[StreamScaleField..], layout.Rate.Denominator);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[StreamRateField..], layout.Rate.Numerator);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[StreamLengthField..], (uint)layout.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[StreamBufferField..], layout.FrameBytes);
        BinaryPrimitives.WriteInt32LittleEndian(fields[StreamQualityField..], -1);
        BinaryPrimitives.WriteInt16LittleEndian(fields[StreamRightField..], (short)layout.Size.Width);
        BinaryPrimitives.WriteInt16LittleEndian(fields[StreamBottomField..], (short)layout.Size.Height);
    }

    /// <summary>Writes BITMAPINFOHEADER for positive-height BI_RGB frames.</summary>
    /// <param name="header">The cleared output at the stream format chunk boundary.</param>
    /// <param name="layout">The validated file layout.</param>
    private static void WriteBitmapHeader(Span<byte> header, in AviLayout layout)
    {
        // Microsoft BITMAPINFOHEADER, Members: BI_RGB is zero and positive biHeight stores rows bottom-up.
        WriteChunkHeader(header, "strf"u8, BitmapHeaderLength);
        var fields = header[ChunkHeaderLength..];
        BinaryPrimitives.WriteUInt32LittleEndian(fields, BitmapHeaderLength);
        BinaryPrimitives.WriteInt32LittleEndian(fields[sizeof(uint)..], layout.Size.Width);
        BinaryPrimitives.WriteInt32LittleEndian(fields[BitmapHeightField..], layout.Size.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(fields[BitmapPlanesField..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(fields[BitmapDepthField..], BitsPerPixel);
        BinaryPrimitives.WriteUInt32LittleEndian(fields[BitmapSizeField..], layout.FrameBytes);
    }
}
