// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Aac;

namespace HyperCodecs.Containers.Avi;

/// <summary>Reads the stream headers and formats of an AVI file's header list.</summary>
/// <remarks>
/// Each "strl" list describes one stream, numbered by its place. Its "strh" chunk is the AVISTREAMHEADER, which gives the type
/// and clock, and its "strf" chunk is a BITMAPINFOHEADER for video or a WAVEFORMATEX for sound. Streams of other types, and
/// streams whose clock has no rate, are not exposed.
/// </remarks>
internal static class AviHeaderReader
{
    /// <summary>The most streams an AVI file can number with two digits.</summary>
    internal const int MostStreams = 100;

    /// <summary>The bytes of a stream header up to and including the sample size.</summary>
    private const int StreamHeaderLength = 48;

    /// <summary>The offset of the handler code in a stream header.</summary>
    private const int HandlerField = 4;

    /// <summary>The offset of the scale in a stream header.</summary>
    private const int ScaleField = 20;

    /// <summary>The offset of the rate in a stream header.</summary>
    private const int RateField = 24;

    /// <summary>The offset of the start in a stream header.</summary>
    private const int StartField = 28;

    /// <summary>The offset of the sample size in a stream header.</summary>
    private const int SampleSizeField = 44;

    /// <summary>The bytes of a BITMAPINFOHEADER.</summary>
    private const int BitmapHeaderLength = 40;

    /// <summary>The offset of the width in a BITMAPINFOHEADER.</summary>
    private const int WidthField = 4;

    /// <summary>The offset of the height in a BITMAPINFOHEADER.</summary>
    private const int HeightField = 8;

    /// <summary>The offset of the compression code in a BITMAPINFOHEADER.</summary>
    private const int CompressionField = 16;

    /// <summary>The offset of the block alignment in a WAVEFORMATEX.</summary>
    private const int BlockAlignField = 12;

    /// <summary>The bytes of a WAVEFORMATEX before its extra bytes.</summary>
    private const int WaveFormatLength = 18;

    /// <summary>The offset of the extra byte count in a WAVEFORMATEX.</summary>
    private const int ExtraLengthField = 16;

    /// <summary>Reads the streams of a header list.</summary>
    /// <param name="window">The file.</param>
    /// <param name="list">The "hdrl" list chunk.</param>
    /// <param name="end">The offset the list must end by.</param>
    /// <param name="streams">Receives the streams by stream number; a stream that is not exposed has no track.</param>
    /// <returns>The number of streams.</returns>
    internal static int Read(FileWindow window, AviChunk list, long end, Span<AviStream> streams)
    {
        var listEnd = Math.Min(list.Data + list.Length, end);
        var count = 0;
        var tracks = 0;
        for (var chunk = AviChunk.Read(window, list.Data + sizeof(uint), listEnd); chunk is { } current && count < streams.Length; chunk = AviChunk.Read(window, current.Next, listEnd))
        {
            if (current.ListType(window) != AviChunkIdentifiers.StreamList)
            {
                continue;
            }

            var stream = ReadStream(window, current, listEnd, tracks);
            tracks += stream.Track is null ? 0 : 1;
            streams[count] = stream;
            count++;
        }

        return count;
    }

    /// <summary>Makes an AAC track configuration: the samples to skip, which AVI does not record, then the AudioSpecificConfig.</summary>
    /// <param name="specific">The AudioSpecificConfig from the format's extra bytes.</param>
    /// <returns>The configuration.</returns>
    internal static byte[] AacConfiguration(ReadOnlySpan<byte> specific)
    {
        var configuration = new byte[AacDecoder.SkipBytes + specific.Length];
        specific.CopyTo(configuration.AsSpan(AacDecoder.SkipBytes));
        return configuration;
    }

    /// <summary>Reads one stream list.</summary>
    /// <param name="window">The file.</param>
    /// <param name="list">The "strl" list chunk.</param>
    /// <param name="end">The offset the list must end by.</param>
    /// <param name="track">The track number the stream gets when it is exposed.</param>
    /// <returns>The stream, with no track when it is not exposed.</returns>
    private static AviStream ReadStream(FileWindow window, AviChunk list, long end, int track)
    {
        var listEnd = Math.Min(list.Data + list.Length, end);
        AviChunk? headerChunk = null;
        AviChunk? formatChunk = null;
        for (var chunk = AviChunk.Read(window, list.Data + sizeof(uint), listEnd); chunk is { } current; chunk = AviChunk.Read(window, current.Next, listEnd))
        {
            if (current.Identifier == AviChunkIdentifiers.StreamHeader)
            {
                headerChunk = current;
            }
            else if (current.Identifier == AviChunkIdentifiers.StreamFormat)
            {
                formatChunk = current;
            }
        }

        if (headerChunk is not { } headerAt || formatChunk is not { } formatAt)
        {
            return default;
        }

        // Each span from the window lasts only until the next read, so the header is taken apart before the format is read.
        var header = Contents(window, headerAt, listEnd);
        if (header.Length < StreamHeaderLength)
        {
            return default;
        }

        var type = BinaryPrimitives.ReadUInt32LittleEndian(header);
        var handler = BinaryPrimitives.ReadUInt32LittleEndian(header[HandlerField..]);
        var timing = new AviTiming(
            BinaryPrimitives.ReadUInt32LittleEndian(header[ScaleField..]),
            BinaryPrimitives.ReadUInt32LittleEndian(header[RateField..]),
            BinaryPrimitives.ReadUInt32LittleEndian(header[StartField..]),
            (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(header[SampleSizeField..]), int.MaxValue));
        return timing.Scale == 0 || timing.Rate == 0 ? default : Describe(type, handler, Contents(window, formatAt, listEnd), new(track, timing));
    }

    /// <summary>Gets a chunk's data, cut at the end of its list or file.</summary>
    /// <param name="window">The file.</param>
    /// <param name="chunk">The chunk.</param>
    /// <param name="end">The offset the data must end by.</param>
    /// <returns>The data, valid until the window is next read.</returns>
    private static ReadOnlySpan<byte> Contents(FileWindow window, AviChunk chunk, long end)
    {
        var length = (int)Math.Min(chunk.Length, Math.Max(end - chunk.Data, 0));
        return window.Get(chunk.Data, length)[..length];
    }

    /// <summary>Describes a stream from its type and format.</summary>
    /// <param name="type">The stream type.</param>
    /// <param name="handler">The handler code of the stream header.</param>
    /// <param name="format">The stream format.</param>
    /// <param name="place">The track number and the stream's clock.</param>
    /// <returns>The stream, with no track when it is not exposed.</returns>
    private static AviStream Describe(uint type, uint handler, ReadOnlySpan<byte> format, AviStreamPlace place) => type switch
    {
        AviChunkIdentifiers.Video when format.Length >= BitmapHeaderLength => DescribeVideo(handler, format, place),
        AviChunkIdentifiers.Audio when format.Length >= WaveFileHeader.PcmSize => DescribeAudio(format, place),
        _ => default,
    };

    /// <summary>Describes a video stream from its BITMAPINFOHEADER.</summary>
    /// <param name="handler">The handler code of the stream header, used when the format's compression code is not known.</param>
    /// <param name="format">The format.</param>
    /// <param name="place">The track number and the stream's clock.</param>
    /// <returns>The stream.</returns>
    private static AviStream DescribeVideo(uint handler, ReadOnlySpan<byte> format, AviStreamPlace place)
    {
        var codec = AviCodecs.VideoCodecOf(BinaryPrimitives.ReadUInt32LittleEndian(format[CompressionField..]));
        codec = codec == MediaCodec.Unknown ? AviCodecs.VideoCodecOf(handler) : codec;
        var width = BinaryPrimitives.ReadInt32LittleEndian(format[WidthField..]);

        // A negative height marks rows stored top first; the size is its magnitude either way.
        var height = Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(format[HeightField..]));

        // The codec's configuration follows the 40-byte header; writers count it in the header's own length field, so that field
        // does not say where it starts. VP6 takes only Flash Video's crop byte, and Motion JPEG's configuration is the MP4 field
        // description, so neither takes these bytes.
        var extra = format[BitmapHeaderLength..];
        var configuration = extra.IsEmpty || codec is MediaCodec.Vp6 or MediaCodec.Vp6Flash or MediaCodec.Vp6Alpha or MediaCodec.MotionJpeg
            ? default
            : extra.ToArray();
        var video = new MediaTrack(place.Track, MediaTrackKind.Video, codec, 0, 0, 0, Math.Max(width, 0), (int)Math.Min(height, int.MaxValue), configuration);
        return new(video, place.Timing);
    }

    /// <summary>Describes a sound stream from its WAVEFORMATEX.</summary>
    /// <param name="format">The format.</param>
    /// <param name="place">The track number and the stream's clock.</param>
    /// <returns>The stream.</returns>
    private static AviStream DescribeAudio(ReadOnlySpan<byte> format, AviStreamPlace place)
    {
        var tag = WaveFileHeader.FormatTagOf(format);
        var codec = AviCodecs.AudioCodecOf(tag);
        var channels = BinaryPrimitives.ReadUInt16LittleEndian(format[WaveFileHeader.ChannelsOffset..]);
        var rate = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(format[WaveFileHeader.RateOffset..]), int.MaxValue);
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(format[WaveFileHeader.BitsOffset..]);
        var extra = format.Length >= WaveFormatLength
            ? format.Slice(WaveFormatLength, Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(format[ExtraLengthField..]), format.Length - WaveFormatLength))
            : default;
        var configuration = codec == MediaCodec.Aac && !extra.IsEmpty ? AacConfiguration(extra) : default(ReadOnlyMemory<byte>);

        // Some writers leave the sample size of uncompressed sound at zero, though every chunk holds whole blocks.
        var blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(format[BlockAlignField..]);
        var uncompressed = WaveFileHeader.UncompressedCodecOf(tag) != MediaCodec.Unknown;
        var timing = place.Timing;
        var clock = uncompressed && timing.SampleSize == 0 ? timing with { SampleSize = blockAlign } : timing;
        return new(new(place.Track, MediaTrackKind.Audio, codec, rate, channels, bits, 0, 0, configuration), clock);
    }
}
