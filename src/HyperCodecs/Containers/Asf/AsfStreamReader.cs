// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Containers.Avi;
using HyperCodecs.H264;

namespace HyperCodecs.Containers.Asf;

/// <summary>Reads a stream properties object: the stream's type, number and format.</summary>
/// <remarks>
/// Sound streams hold a WAVEFORMATEX and picture streams hold their size and a BITMAPINFOHEADER. Streams of other types, and
/// streams whose properties are damaged, are not exposed.
/// </remarks>
internal static class AsfStreamReader
{
    /// <summary>The largest stream properties object read, to bound the memory a damaged header can ask for.</summary>
    private const int LargestObject = 1 << 20;

    /// <summary>The bytes of the object's data before the type-specific data.</summary>
    private const int FixedLength = 54;

    /// <summary>The offset of the type-specific data length in the object's data.</summary>
    private const int TypeSpecificLengthField = 40;

    /// <summary>The offset of the flags in the object's data.</summary>
    private const int FlagsField = 48;

    /// <summary>The bit of the flags that marks an encrypted stream.</summary>
    private const int EncryptedFlag = 0x8000;

    /// <summary>The offset of the average bytes a second in a WAVEFORMATEX.</summary>
    private const int AverageBytesField = 8;

    /// <summary>The bytes of a WAVEFORMATEX before its extra bytes.</summary>
    private const int WaveFormatLength = 18;

    /// <summary>The offset of the extra byte count in a WAVEFORMATEX.</summary>
    private const int ExtraLengthField = 16;

    /// <summary>The bytes of a picture stream's type-specific data before its BITMAPINFOHEADER.</summary>
    private const int VideoPrefixLength = 11;

    /// <summary>The offset of the format data size in a picture stream's type-specific data.</summary>
    private const int FormatSizeField = 9;

    /// <summary>The bytes of a BITMAPINFOHEADER.</summary>
    private const int BitmapHeaderLength = 40;

    /// <summary>The offset of the width in a BITMAPINFOHEADER.</summary>
    private const int WidthField = 4;

    /// <summary>The offset of the height in a BITMAPINFOHEADER.</summary>
    private const int HeightField = 8;

    /// <summary>The offset of the compression code in a BITMAPINFOHEADER.</summary>
    private const int CompressionField = 16;

    /// <summary>Reads a stream properties object.</summary>
    /// <param name="window">The file.</param>
    /// <param name="header">The object, which must lie within the file.</param>
    /// <param name="track">The track number the stream gets when it is exposed.</param>
    /// <returns>The stream with its number, or <see langword="null"/> when it is not exposed.</returns>
    internal static AsfStreamNumbered? Read(FileWindow window, AsfObjectHeader header, int track)
    {
        if (header.Size > LargestObject || header.Size - AsfObjectHeader.Length < FixedLength)
        {
            return null;
        }

        var length = (int)(header.Size - AsfObjectHeader.Length);
        var data = window.Get(header.Data, length);
        if (data.Length < length)
        {
            return null;
        }

        var number = BinaryPrimitives.ReadUInt16LittleEndian(data[FlagsField..]) & AsfStream.NumberMask;
        var specificLength = BinaryPrimitives.ReadUInt32LittleEndian(data[TypeSpecificLengthField..]);
        if (number == 0 || specificLength > length - FixedLength)
        {
            return null;
        }

        var specific = data.Slice(FixedLength, (int)specificLength);
        var encrypted = (BinaryPrimitives.ReadUInt16LittleEndian(data[FlagsField..]) & EncryptedFlag) != 0;
        var type = new Guid(data[..AsfObjectHeader.GuidLength], false);
        return Describe(type, specific, number, track, encrypted);
    }

    /// <summary>Describes a stream from its type and type-specific data.</summary>
    /// <param name="type">The stream type.</param>
    /// <param name="specific">The type-specific data.</param>
    /// <param name="number">The stream number.</param>
    /// <param name="track">The track number.</param>
    /// <param name="encrypted">Whether the stream is encrypted.</param>
    /// <returns>The stream, or <see langword="null"/> when the type is not sound or pictures or the data is too short.</returns>
    private static AsfStreamNumbered? Describe(Guid type, ReadOnlySpan<byte> specific, int number, int track, bool encrypted)
    {
        if (type == AsfGuids.AudioMedia)
        {
            return DescribeAudio(specific, number, track, encrypted);
        }

        return type == AsfGuids.VideoMedia ? DescribeVideo(specific, number, track, encrypted) : null;
    }

    /// <summary>Describes a sound stream from its WAVEFORMATEX.</summary>
    /// <param name="format">The format.</param>
    /// <param name="number">The stream number.</param>
    /// <param name="track">The track number.</param>
    /// <param name="encrypted">Whether the stream is encrypted, which leaves it with no codec.</param>
    /// <returns>The stream, or <see langword="null"/> when the format is too short.</returns>
    private static AsfStreamNumbered? DescribeAudio(ReadOnlySpan<byte> format, int number, int track, bool encrypted)
    {
        if (format.Length < WaveFileHeader.PcmSize)
        {
            return null;
        }

        var codec = encrypted ? MediaCodec.Unknown : AsfCodecs.AudioCodecOf(WaveFileHeader.FormatTagOf(format));
        var channels = BinaryPrimitives.ReadUInt16LittleEndian(format[WaveFileHeader.ChannelsOffset..]);
        var rate = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(format[WaveFileHeader.RateOffset..]), int.MaxValue);
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(format[WaveFileHeader.BitsOffset..]);
        var extra = format.Length >= WaveFormatLength
            ? format.Slice(WaveFormatLength, Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(format[ExtraLengthField..]), format.Length - WaveFormatLength))
            : default;
        var configuration = codec == MediaCodec.Aac && !extra.IsEmpty ? AviHeaderReader.AacConfiguration(extra) : default(ReadOnlyMemory<byte>);
        var bytesPerSecond = BinaryPrimitives.ReadUInt32LittleEndian(format[AverageBytesField..]);
        var audioTrack = new MediaTrack(track, MediaTrackKind.Audio, codec, rate, channels, bits, 0, 0, configuration);
        return new(number, audioTrack, new(audioTrack, 0, bytesPerSecond));
    }

    /// <summary>Describes a picture stream from its type-specific data.</summary>
    /// <param name="specific">The type-specific data: the picture size, then a BITMAPINFOHEADER and the codec's own bytes.</param>
    /// <param name="number">The stream number.</param>
    /// <param name="track">The track number.</param>
    /// <param name="encrypted">Whether the stream is encrypted, which leaves it with no codec.</param>
    /// <returns>The stream, or <see langword="null"/> when the format is too short.</returns>
    private static AsfStreamNumbered? DescribeVideo(ReadOnlySpan<byte> specific, int number, int track, bool encrypted)
    {
        if (specific.Length < VideoPrefixLength)
        {
            return null;
        }

        var format = specific[VideoPrefixLength..];
        format = format[..Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(specific[FormatSizeField..]), format.Length)];
        if (format.Length < BitmapHeaderLength)
        {
            return null;
        }

        var codec = encrypted ? MediaCodec.Unknown : AviCodecs.VideoCodecOf(BinaryPrimitives.ReadUInt32LittleEndian(format[CompressionField..]));
        var width = Math.Max(BinaryPrimitives.ReadInt32LittleEndian(format[WidthField..]), 0);

        // A negative height marks rows stored top first; the size is its magnitude either way.
        var height = (int)Math.Min(Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(format[HeightField..])), int.MaxValue);
        var configuration = ConfigurationOf(codec, format[BitmapHeaderLength..]);
        var videoTrack = new MediaTrack(track, MediaTrackKind.Video, codec, 0, 0, 0, width, height, configuration);
        return new(number, videoTrack, new(videoTrack, 0, 0));
    }

    /// <summary>Gets the configuration a picture codec is set up with from the bytes after the BITMAPINFOHEADER.</summary>
    /// <param name="codec">The codec.</param>
    /// <param name="extra">The bytes after the header.</param>
    /// <returns>The configuration, which is empty when the codec takes none.</returns>
    /// <remarks>VP6 takes only Flash Video's crop byte and Motion JPEG's configuration is the MP4 field description, so neither takes these bytes.</remarks>
    private static ReadOnlyMemory<byte> ConfigurationOf(MediaCodec codec, ReadOnlySpan<byte> extra) => codec switch
    {
        _ when extra.IsEmpty => default,
        MediaCodec.H264 => H264ByteStreamConfiguration.From(extra),
        MediaCodec.Vp6 or MediaCodec.Vp6Flash or MediaCodec.Vp6Alpha or MediaCodec.MotionJpeg => default,
        _ => extra.ToArray(),
    };
}
