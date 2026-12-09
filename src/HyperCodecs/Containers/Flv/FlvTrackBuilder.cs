// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Aac;
using HyperCodecs.Bits;
using HyperCodecs.H264;
using HyperCodecs.Images;
using HyperCodecs.Video.H263;
using HyperCodecs.Video.ScreenVideo;
using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Containers.Flv;

/// <summary>Collects what an FLV file says about its video and audio streams while its tags are indexed, then describes them as tracks.</summary>
internal ref struct FlvTrackBuilder
{
    /// <summary>The bytes of the first picture read to find its size from the codec's own header.</summary>
    internal const int PictureProbeBytes = 32;

    /// <summary>The bytes of the colour picture length at the start of a VP6A picture.</summary>
    private const int Vp6AlphaLengthBytes = 3;

    /// <summary>The shift of the column cut in the VP6 crop byte.</summary>
    private const int Vp6CropShift = 4;

    /// <summary>The mask of the row cut in the VP6 crop byte.</summary>
    private const int Vp6CropMask = 0x0F;

    /// <summary>The header of the first video tag that held a picture or a configuration.</summary>
    private FlvVideoHeader? _video;

    /// <summary>The AVC decoder configuration record, or empty.</summary>
    private byte[] _videoConfiguration;

    /// <summary>Whether a picture has been probed for its size.</summary>
    private bool _probedPicture;

    /// <summary>The size the first picture's header gives, or null.</summary>
    private ImageSize? _pictureSize;

    /// <summary>The header of the first audio tag.</summary>
    private FlvAudioHeader? _audio;

    /// <summary>The AAC decoder configuration: the priming count, then the AudioSpecificConfig; or empty.</summary>
    private byte[] _audioConfiguration;

    /// <summary>Initializes a new instance of the <see cref="FlvTrackBuilder"/> struct with nothing collected.</summary>
    public FlvTrackBuilder()
    {
        _videoConfiguration = [];
        _audioConfiguration = [];
        Metadata = FlvMetadata.Empty;
    }

    /// <summary>Gets or sets the onMetaData properties.</summary>
    internal FlvMetadata Metadata { get; set; }

    /// <summary>Records a video tag's header, keeping the first stream description, the first AVC configuration and the first picture's size.</summary>
    /// <param name="header">The tag's video header.</param>
    /// <param name="data">The tag data, or at least its first <see cref="PictureProbeBytes"/> bytes for a picture and all of it for a configuration.</param>
    internal void AddVideo(FlvVideoHeader header, ReadOnlySpan<byte> data)
    {
        _video ??= header;
        if (header.CodecIdentifier == FlvVideoHeader.AvcCodec && header.PacketType == FlvVideoHeader.ConfigurationPacket && _videoConfiguration.Length == 0)
        {
            _videoConfiguration = data[header.HeaderLength..].ToArray();
        }
        else if (header.HoldsPicture && !_probedPicture)
        {
            ProbePicture(header, data);
        }
    }

    /// <summary>Records an audio tag's header, keeping the first stream description and the first AAC configuration.</summary>
    /// <param name="header">The tag's audio header.</param>
    /// <param name="data">The tag data, all of it for an AAC configuration.</param>
    internal void AddAudio(FlvAudioHeader header, ReadOnlySpan<byte> data)
    {
        _audio ??= header;
        if (header.HoldsSound || _audioConfiguration.Length != 0)
        {
            return;
        }

        // The AAC decoder's configuration starts with the 32-bit count of priming samples to drop, which FLV does not record.
        var specific = data[FlvAudioHeader.AacHeaderLength..];
        _audioConfiguration = new byte[AacDecoder.SkipBytes + specific.Length];
        specific.CopyTo(_audioConfiguration.AsSpan(AacDecoder.SkipBytes));
    }

    /// <summary>Describes the streams as tracks, video first.</summary>
    /// <returns>The tracks.</returns>
    internal readonly MediaTrack[] Build()
    {
        var tracks = new MediaTrack[(_video is null ? 0 : 1) + (_audio is null ? 0 : 1)];
        var index = 0;
        if (_video is { } video)
        {
            tracks[index] = BuildVideo(video.CodecIdentifier, index);
            index++;
        }

        if (_audio is { } audio)
        {
            tracks[index] = BuildAudio(audio, index);
        }

        return tracks;
    }

    /// <summary>Maps an FLV codec number to the codec this library names it.</summary>
    /// <param name="codecIdentifier">The CodecID field.</param>
    /// <returns>The codec, or <see cref="MediaCodec.Unknown"/>.</returns>
    private static MediaCodec VideoCodec(int codecIdentifier) => codecIdentifier switch
    {
        FlvVideoHeader.SorensonCodec => MediaCodec.SorensonSpark,
        FlvVideoHeader.ScreenVideoCodec => MediaCodec.ScreenVideo,
        FlvVideoHeader.ScreenVideo2Codec => MediaCodec.ScreenVideo2,
        FlvVideoHeader.Vp6Codec => MediaCodec.Vp6Flash,
        FlvVideoHeader.Vp6AlphaCodec => MediaCodec.Vp6Alpha,
        FlvVideoHeader.AvcCodec => MediaCodec.H264,
        _ => MediaCodec.Unknown,
    };

    /// <summary>Reads the visible size of a VP6 key picture.</summary>
    /// <param name="header">The tag's video header.</param>
    /// <param name="crop">The byte giving the columns (high four bits) and rows (low four bits) to cut.</param>
    /// <param name="picture">The start of the picture, after the tag header.</param>
    /// <returns>The size, or null when the picture is not a readable key picture.</returns>
    private static ImageSize? Vp6Size(FlvVideoHeader header, byte crop, ReadOnlySpan<byte> picture)
    {
        // A VP6A picture starts with the 24-bit length of its colour picture.
        var colour = header.CodecIdentifier == FlvVideoHeader.Vp6AlphaCodec ? picture[Math.Min(picture.Length, Vp6AlphaLengthBytes)..] : picture;

        // A cut is at most 15 and a coded size at least one 16-sample macroblock, so the size stays positive.
        return Vp6HeaderReader.CodedSize(colour) is { } coded
            ? new(coded.Width - (crop >> Vp6CropShift), coded.Height - (crop & Vp6CropMask))
            : null;
    }

    /// <summary>Reads the size from a Sorenson Spark picture header.</summary>
    /// <param name="picture">The start of the picture.</param>
    /// <returns>The size, or null when the header cannot be read.</returns>
    private static ImageSize? SorensonSize(ReadOnlySpan<byte> picture)
    {
        try
        {
            var bits = new MostSignificantBitReader(picture);
            var format = H263SorensonHeader.Read(ref bits, CancellationToken.None).Format;
            return new(format.Width, format.Height);
        }
        catch (InvalidDataException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Reads the size from a Screen Video picture header.</summary>
    /// <param name="picture">The start of the picture.</param>
    /// <param name="isVersionTwo">Whether the picture is Screen Video version 2.</param>
    /// <returns>The size, or null when the header cannot be read.</returns>
    private static ImageSize? ScreenVideoSize(ReadOnlySpan<byte> picture, bool isVersionTwo)
    {
        try
        {
            var header = ScreenVideoHeader.Read(picture, isVersionTwo);
            return new(header.ImageWidth, header.ImageHeight);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Reads the sample rate and channels from an AAC AudioSpecificConfig.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The configuration, or null when it is not one the AAC decoder reads.</returns>
    private static AacConfiguration? ReadAacConfiguration(ReadOnlySpan<byte> configuration)
    {
        try
        {
            return configuration.IsEmpty ? null : AacConfiguration.Parse(configuration);
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Reads the size of the first picture, and the crop byte that comes before a VP6 picture.</summary>
    /// <param name="header">The tag's video header.</param>
    /// <param name="data">The tag data.</param>
    private void ProbePicture(FlvVideoHeader header, ReadOnlySpan<byte> data)
    {
        _probedPicture = true;
        var picture = data[header.HeaderLength..];
        if (header.CodecIdentifier == FlvVideoHeader.SorensonCodec)
        {
            _pictureSize = SorensonSize(picture);
            return;
        }

        if (header.CodecIdentifier is FlvVideoHeader.ScreenVideoCodec or FlvVideoHeader.ScreenVideo2Codec)
        {
            _pictureSize = ScreenVideoSize(picture, header.CodecIdentifier == FlvVideoHeader.ScreenVideo2Codec);
            return;
        }

        if (header.CodecIdentifier is not (FlvVideoHeader.Vp6Codec or FlvVideoHeader.Vp6AlphaCodec))
        {
            return;
        }

        // The byte before the picture gives the columns and rows to cut from the coded picture.
        var crop = data[header.HeaderLength - 1];
        _videoConfiguration = [crop];
        _pictureSize = Vp6Size(header, crop, picture);
    }

    /// <summary>Describes the video stream.</summary>
    /// <param name="codecIdentifier">The FLV codec number.</param>
    /// <param name="index">The track number.</param>
    /// <returns>The track.</returns>
    private readonly MediaTrack BuildVideo(int codecIdentifier, int index)
    {
        var codec = VideoCodec(codecIdentifier);
        var configuration = codec is MediaCodec.H264 or MediaCodec.Vp6Flash or MediaCodec.Vp6Alpha ? _videoConfiguration : [];
        var size = codec == MediaCodec.H264 ? H264Decoder.ConfiguredSize(configuration) : _pictureSize;
        var width = size?.Width ?? Metadata.Width;
        var height = size?.Height ?? Metadata.Height;
        return new(index, MediaTrackKind.Video, codec, 0, 0, 0, width, height, configuration);
    }

    /// <summary>Describes the audio stream.</summary>
    /// <param name="header">The first audio tag's header.</param>
    /// <param name="index">The track number.</param>
    /// <returns>The track.</returns>
    private readonly MediaTrack BuildAudio(FlvAudioHeader header, int index)
    {
        if (header.Codec != MediaCodec.Aac)
        {
            return new(index, MediaTrackKind.Audio, header.Codec, header.SampleRate, header.Channels, header.BitsPerSample, 0, 0, default);
        }

        var configuration = _audioConfiguration.Length != 0 ? _audioConfiguration : new byte[AacDecoder.SkipBytes];
        var specific = ReadAacConfiguration(configuration.AsSpan(AacDecoder.SkipBytes));
        var rate = specific?.SampleRate ?? header.SampleRate;
        var channels = specific is { Channels: > 0 } found ? found.Channels : header.Channels;
        return new(index, MediaTrackKind.Audio, MediaCodec.Aac, rate, channels, header.BitsPerSample, 0, 0, configuration);
    }
}
