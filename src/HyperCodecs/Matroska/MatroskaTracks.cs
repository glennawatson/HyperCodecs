// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Opus;

namespace HyperCodecs.Matroska;

/// <summary>Turns the track entries of a Matroska file into tracks the library can describe, and finds the coding of each.</summary>
internal static class MatroskaTracks
{
    /// <summary>The track type of pictures.</summary>
    private const int PictureType = 1;

    /// <summary>The track type of sound.</summary>
    private const int SoundType = 2;

    /// <summary>The track type of subtitles.</summary>
    private const int SubtitleType = 17;

    /// <summary>The nanoseconds in a second.</summary>
    private const double NanosecondsPerSecond = 1e9;

    /// <summary>The count that starts the Xiph laced list of the three Vorbis headers: the number of lengths, which is one fewer than the headers.</summary>
    private const int VorbisLacedHeaders = 2;

    /// <summary>The bytes of two lengths in the Vorbis configuration.</summary>
    private const int TwoLengths = sizeof(int) << 1;

    /// <summary>The byte value that says a length in a Xiph laced list continues in the next byte.</summary>
    private const int LacingContinues = 255;

    /// <summary>The bytes of the marker, block header and stream information that start the FLAC codec private data.</summary>
    private const int FlacMarkerAndHeader = 8;

    /// <summary>The bytes of a FLAC stream information block.</summary>
    private const int FlacStreamInformation = 34;

    /// <summary>Gets the name of the Opus codec.</summary>
    private static ReadOnlySpan<byte> OpusName => "A_OPUS"u8;

    /// <summary>Reads the tracks element.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="tracks">The tracks element.</param>
    /// <returns>The tracks the library can list, in file order.</returns>
    internal static List<MatroskaTrack> Read(ReadOnlySpan<byte> data, EbmlElement tracks)
    {
        var result = new List<MatroskaTrack>();
        var position = tracks.Start;
        while (Ebml.Next(data, ref position, tracks.End, out var element))
        {
            if (element.Identifier != MatroskaIdentifiers.TrackEntry)
            {
                continue;
            }

            var fields = MatroskaTrackFields.Read(data, element);
            if (fields.Type is not (PictureType or SoundType or SubtitleType))
            {
                continue;
            }

            var identifier = Ebml.ReadIdentifier(data[fields.CodecIdentifier.Start..fields.CodecIdentifier.End]);
            var track = Describe(fields, result.Count, identifier);
            result.Add(new(fields.Number, track, fields.DefaultDuration / NanosecondsPerSecond, fields.CodecDelay / NanosecondsPerSecond));
        }

        return result;
    }

    /// <summary>Describes a track.</summary>
    /// <param name="fields">What the track entry says.</param>
    /// <param name="index">The track's number in the list.</param>
    /// <param name="identifier">The encoded ASCII codec name.</param>
    /// <returns>The track.</returns>
    private static MediaTrack Describe(MatroskaTrackFields fields, int index, ReadOnlySpan<byte> identifier)
    {
        if (fields.Type == SoundType)
        {
            var (codec, configuration) = DescribeSound(identifier, fields.Private.Span);
            var rate = codec == MediaCodec.Opus ? OpusHead.OutputRate : (int)fields.Rate;
            var bits = codec is MediaCodec.Pcm or MediaCodec.PcmFloat ? fields.BitDepth : 0;
            return new(index, MediaTrackKind.Audio, codec, rate, fields.Channels, bits, 0, 0, configuration);
        }

        if (fields.Type == PictureType)
        {
            var codec = DescribePicture(identifier, !fields.Private.IsEmpty);
            return new(index, MediaTrackKind.Video, codec, 0, 0, 0, fields.Width, fields.Height, fields.Private);
        }

        var isText = identifier.SequenceEqual("S_TEXT/UTF8"u8) || identifier.SequenceEqual("S_TEXT/WEBVTT"u8);
        return new(index, MediaTrackKind.Caption, isText ? MediaCodec.Text : MediaCodec.Unknown, 0, 0, 0, 0, 0, default);
    }

    /// <summary>Recognizes picture codecs and keeps the configuration requirement of the codecs that use it.</summary>
    /// <param name="identifier">The Matroska Codec ID.</param>
    /// <param name="configured">Whether CodecPrivate is present.</param>
    /// <returns>The track's coding.</returns>
    private static MediaCodec DescribePicture(ReadOnlySpan<byte> identifier, bool configured) =>
        identifier switch
        {
            _ when identifier.SequenceEqual("V_VP8"u8) => MediaCodec.Vp8,
            _ when identifier.SequenceEqual("V_VP9"u8) => MediaCodec.Vp9,
            _ when identifier.SequenceEqual("V_AV1"u8) => MediaCodec.Av1,
            _ when identifier.SequenceEqual("V_MJPEG"u8) => MediaCodec.MotionJpeg,
            _ when identifier.SequenceEqual("V_MPEG1"u8) => MediaCodec.Mpeg1Video,
            _ when identifier.SequenceEqual("V_MPEG2"u8) => MediaCodec.Mpeg2Video,
            _ when identifier.SequenceEqual("V_MPEG4/ISO/SP"u8) || identifier.SequenceEqual("V_MPEG4/ISO/ASP"u8) || identifier.SequenceEqual("V_MPEG4/ISO/AP"u8) => MediaCodec.Mpeg4Visual,
            _ when !configured => MediaCodec.Unknown,
            _ when identifier.SequenceEqual("V_MPEG4/ISO/AVC"u8) => MediaCodec.H264,
            _ when identifier.SequenceEqual("V_MPEGH/ISO/HEVC"u8) => MediaCodec.H265,
            _ when identifier.SequenceEqual("V_FFV1"u8) => MediaCodec.Ffv1,
            _ => MediaCodec.Unknown,
        };

    /// <summary>Finds the coding of a sound track and the configuration its decoder takes.</summary>
    /// <param name="name">The codec name.</param>
    /// <param name="data">The codec private data.</param>
    /// <returns>The coding and its configuration.</returns>
    private static CodecSetup DescribeSound(ReadOnlySpan<byte> name, ReadOnlySpan<byte> data) =>
        name switch
        {
            _ when name.SequenceEqual(OpusName) && data.Length > OpusName.Length => new(MediaCodec.Opus, data.ToArray()),
            _ when name.SequenceEqual("A_VORBIS"u8) => BuildVorbis(data),
            _ when name.SequenceEqual("A_AAC"u8) && !data.IsEmpty => new(MediaCodec.Aac, PrefixSkip(data)),
            _ when name.SequenceEqual("A_FLAC"u8) && data.Length >= FlacMarkerAndHeader + FlacStreamInformation =>
                new(MediaCodec.Flac, data.Slice(FlacMarkerAndHeader, FlacStreamInformation).ToArray()),
            _ when name.SequenceEqual("A_MPEG/L3"u8) => new(MediaCodec.Mp3, default),
            _ when name.SequenceEqual("A_MPEG/L2"u8) || name.SequenceEqual("A_MPEG/L1"u8) => new(MediaCodec.Mp2, default),
            _ when name.SequenceEqual("A_PCM/INT/LIT"u8) => new(MediaCodec.Pcm, default),
            _ when name.SequenceEqual("A_PCM/FLOAT/IEEE"u8) => new(MediaCodec.PcmFloat, default),
            _ => new(MediaCodec.Unknown, default),
        };

    /// <summary>Puts the zero count of samples to skip in front of an audio specific config.</summary>
    /// <param name="configuration">The audio specific config.</param>
    /// <returns>The configuration the AAC decoder takes.</returns>
    private static byte[] PrefixSkip(ReadOnlySpan<byte> configuration)
    {
        var result = new byte[sizeof(int) + configuration.Length];
        configuration.CopyTo(result.AsSpan(sizeof(int)));
        return result;
    }

    /// <summary>Builds the Vorbis decoder's configuration from the three headers, which Matroska keeps in a Xiph laced list.</summary>
    /// <param name="data">The codec private data.</param>
    /// <returns>The coding and its configuration, or an unknown coding when the list is damaged.</returns>
    private static CodecSetup BuildVorbis(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty || data[0] != VorbisLacedHeaders)
        {
            return new(MediaCodec.Unknown, default);
        }

        var position = 1;
        var identification = ReadLacedLength(data, ref position);
        var comment = ReadLacedLength(data, ref position);
        var setupStart = position + identification + comment;
        if (identification < 0 || comment < 0 || setupStart > data.Length)
        {
            return new(MediaCodec.Unknown, default);
        }

        var setup = data[setupStart..];
        var result = new byte[TwoLengths + identification + setup.Length];
        BinaryPrimitives.WriteInt32LittleEndian(result, identification);
        data.Slice(position, identification).CopyTo(result.AsSpan(sizeof(int)));
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(sizeof(int) + identification), setup.Length);
        setup.CopyTo(result.AsSpan(TwoLengths + identification));
        return new(MediaCodec.Vorbis, result);
    }

    /// <summary>Reads one length of a Xiph laced list: bytes of 255 add up until a smaller byte ends the number.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="position">The position of the length, which moves past it.</param>
    /// <returns>The length, or -1 when the bytes run out.</returns>
    private static int ReadLacedLength(ReadOnlySpan<byte> data, ref int position)
    {
        var length = 0;
        while (position < data.Length)
        {
            var next = data[position];
            position++;
            length += next;
            if (next != LacingContinues)
            {
                return length;
            }
        }

        return -1;
    }
}
