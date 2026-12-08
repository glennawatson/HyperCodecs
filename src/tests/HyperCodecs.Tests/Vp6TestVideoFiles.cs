// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace HyperCodecs.Tests;

/// <summary>Wraps VP6 pictures in the AVI and Flash Video files the decoder tests read.</summary>
internal static class Vp6TestVideoFiles
{
    /// <summary>The FLV codec number of VP6.</summary>
    internal const int FlvVp6Codec = 4;

    /// <summary>The FLV codec number of VP6 with alpha.</summary>
    internal const int FlvVp6AlphaCodec = 5;

    /// <summary>The bytes of a main AVI header.</summary>
    private const int MainHeaderLength = 56;

    /// <summary>The bytes of an AVIOLDINDEX entry.</summary>
    private const int IndexEntryLength = 16;

    /// <summary>The picture rate of the built files, in pictures a second.</summary>
    private const uint FramesPerSecond = 25;

    /// <summary>The microseconds one picture lasts.</summary>
    private const uint MicrosecondsPerFrame = 40_000;

    /// <summary>The milliseconds one picture lasts.</summary>
    private const int MillisecondsPerFrame = 40;

    /// <summary>The AVI main header flag that says the file has an "idx1" index.</summary>
    private const uint HasIndexFlag = 0x10;

    /// <summary>The index entry flag of a key picture.</summary>
    private const uint KeyFlag = 0x10;

    /// <summary>The offset of the length in a stream header's data.</summary>
    private const int StreamLengthField = 32;

    /// <summary>The offset of the suggested buffer size in a stream header's data.</summary>
    private const int StreamBufferField = 36;

    /// <summary>The offset of the frame rectangle's right edge in a stream header's data.</summary>
    private const int StreamRightField = 52;

    /// <summary>The offset of the frame rectangle's bottom edge in a stream header's data.</summary>
    private const int StreamBottomField = 54;

    /// <summary>The offset of the chunk data after its eight byte header.</summary>
    private const int ChunkHeaderLength = 8;

    /// <summary>The offset of the picture time in the main header.</summary>
    private const int MainTimeField = 0;

    /// <summary>The offset of the flags in the main header.</summary>
    private const int MainFlagsField = 12;

    /// <summary>The offset of the picture count in the main header.</summary>
    private const int MainFramesField = 16;

    /// <summary>The offset of the stream count in the main header.</summary>
    private const int MainStreamsField = 24;

    /// <summary>The offset of the suggested buffer size in the main header.</summary>
    private const int MainBufferField = 28;

    /// <summary>The offset of the width in the main header.</summary>
    private const int MainWidthField = 32;

    /// <summary>The offset of the height in the main header.</summary>
    private const int MainHeightField = 36;

    /// <summary>The bit that marks a picture that is not a key picture.</summary>
    private const int InterFlag = 0x80;

    /// <summary>The shift of the frame type in the first byte of Flash Video picture data.</summary>
    private const int FrameTypeShift = 4;

    /// <summary>The Flash Video frame type of a key picture.</summary>
    private const int KeyFrameType = 1;

    /// <summary>The Flash Video frame type of an inter picture.</summary>
    private const int InterFrameType = 2;

    /// <summary>The Flash Video header flag byte that says the file holds video only.</summary>
    private const int VideoOnlyFlags = 1;

    /// <summary>The position of the Flash Video header flag byte.</summary>
    private const int FlagsPosition = 4;

    /// <summary>Builds an AVI file whose one video stream holds the pictures, with an "idx1" index.</summary>
    /// <param name="compression">The four-character compression code, such as "VP60".</param>
    /// <param name="width">The width of the picture the format states.</param>
    /// <param name="height">The height of the picture the format states.</param>
    /// <param name="pictures">The pictures.</param>
    /// <returns>The file.</returns>
    internal static byte[] Avi(string compression, int width, int height, IReadOnlyList<byte[]> pictures)
    {
        var chunks = new byte[pictures.Count][];
        var index = new byte[pictures.Count * IndexEntryLength];
        var offset = sizeof(uint);
        for (var picture = 0; picture < pictures.Count; picture++)
        {
            chunks[picture] = AviTestChunks.Chunk("00dc", pictures[picture]);
            WriteIndexEntry(index.AsSpan(picture * IndexEntryLength), pictures[picture], offset);
            offset += chunks[picture].Length;
        }

        var stream = AviTestChunks.List(
            "strl",
            StreamHeader(compression, width, height, pictures.Count),
            AviTestChunks.BitmapFormat(compression, width, height, []));
        var header = AviTestChunks.List("hdrl", MainHeader(width, height, pictures.Count), stream);
        return AviTestChunks.Riff("AVI ", header, AviTestChunks.List("movi", chunks), AviTestChunks.Chunk("idx1", index));
    }

    /// <summary>Builds a Flash Video file whose one video track holds the pictures.</summary>
    /// <param name="codec">The Flash Video codec number.</param>
    /// <param name="crop">The byte before each picture that gives the columns and rows to cut from the coded picture.</param>
    /// <param name="pictures">The pictures: for VP6, a VP6 picture; for VP6 with alpha, the colour picture's length, the colour picture and the alpha picture.</param>
    /// <returns>The file.</returns>
    internal static byte[] Flv(int codec, byte crop, IReadOnlyList<byte[]> pictures)
    {
        var file = new FlvTestFile();
        var keyAt = codec == FlvVp6AlphaCodec ? Vp6TestAlphaPictures.LengthBytes : 0;
        for (var picture = 0; picture < pictures.Count; picture++)
        {
            var frameType = (pictures[picture][keyAt] & InterFlag) == 0 ? KeyFrameType : InterFrameType;
            byte[] data = [(byte)((frameType << FrameTypeShift) | codec), crop, .. pictures[picture]];
            _ = file.Tag(FlvTestFile.VideoType, picture * MillisecondsPerFrame, data);
        }

        var bytes = file.ToArray();
        bytes[FlagsPosition] = VideoOnlyFlags;
        return bytes;
    }

    /// <summary>Builds the main AVI header.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="pictures">The number of pictures.</param>
    /// <returns>The "avih" chunk.</returns>
    private static byte[] MainHeader(int width, int height, int pictures)
    {
        var data = new byte[MainHeaderLength];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(MainTimeField), MicrosecondsPerFrame);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(MainFlagsField), HasIndexFlag);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(MainFramesField), (uint)pictures);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(MainStreamsField), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(MainBufferField), (uint)(width * height));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(MainWidthField), (uint)width);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(MainHeightField), (uint)height);
        return AviTestChunks.Chunk("avih", data);
    }

    /// <summary>Builds the video stream header.</summary>
    /// <param name="compression">The handler code.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="pictures">The number of pictures.</param>
    /// <returns>The "strh" chunk.</returns>
    private static byte[] StreamHeader(string compression, int width, int height, int pictures)
    {
        var chunk = AviTestChunks.StreamHeader("vids", compression, new(1, FramesPerSecond, 0, 0));
        var data = chunk.AsSpan(ChunkHeaderLength);
        BinaryPrimitives.WriteUInt32LittleEndian(data[StreamLengthField..], (uint)pictures);
        BinaryPrimitives.WriteUInt32LittleEndian(data[StreamBufferField..], (uint)(width * height));
        BinaryPrimitives.WriteUInt16LittleEndian(data[StreamRightField..], (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(data[StreamBottomField..], (ushort)height);
        return chunk;
    }

    /// <summary>Writes the "idx1" entry of one picture.</summary>
    /// <param name="entry">The 16 bytes of the entry.</param>
    /// <param name="picture">The picture.</param>
    /// <param name="offset">The offset of the picture's chunk from the "movi" list's type code.</param>
    private static void WriteIndexEntry(Span<byte> entry, byte[] picture, int offset)
    {
        const int FlagsField = 4;
        const int OffsetField = 8;
        const int SizeField = 12;
        _ = Encoding.ASCII.GetBytes("00dc", entry);
        var isKey = (picture[0] & InterFlag) == 0;
        BinaryPrimitives.WriteUInt32LittleEndian(entry[FlagsField..], isKey ? KeyFlag : 0);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[OffsetField..], (uint)offset);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[SizeField..], (uint)picture.Length);
    }
}
