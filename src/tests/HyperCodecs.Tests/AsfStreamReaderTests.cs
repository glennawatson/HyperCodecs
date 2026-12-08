// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;
using HyperCodecs.Containers.Asf;
using static HyperCodecs.Tests.AsfTestFiles;

namespace HyperCodecs.Tests;

/// <summary>Checks that stream properties objects become tracks with the right codec, format and configuration, and that damaged ones are not exposed.</summary>
public sealed class AsfStreamReaderTests
{
    /// <summary>The track number the tests give.</summary>
    private const int Track = 3;

    /// <summary>The stream number the tests give.</summary>
    private const int Number = 5;

    /// <summary>The WAVE format tag of AAC that FFmpeg and others write.</summary>
    private const int AacTag = 0x00FF;

    /// <summary>The WAVE format tag of raw AAC as Windows writes it.</summary>
    private const int MpegFourAacTag = 0xA106;

    /// <summary>The WAVE format tag of Windows Media Audio, which this library does not decode.</summary>
    private const int WmaTag = 0x0161;

    /// <summary>The sample rate of the test sound.</summary>
    private const int Rate = 44_100;

    /// <summary>The average bytes a second of the test sound.</summary>
    private const int Bytes = 176_400;

    /// <summary>The channels of the test sound.</summary>
    private const int Channels = 2;

    /// <summary>The bits in a sample of the test sound.</summary>
    private const int Bits = 16;

    /// <summary>The bytes of the AudioSpecificConfig the AAC tests use.</summary>
    private const int ConfigurationLength = 2;

    /// <summary>The bytes a track's AAC configuration adds in front of the AudioSpecificConfig.</summary>
    private const int SkipLength = 4;

    /// <summary>The width of the test pictures.</summary>
    private const int Width = 64;

    /// <summary>The height of the test pictures.</summary>
    private const int Height = 48;

    /// <summary>The bytes of the H.264 parameter sets in the configuration the H.264 test expects: two sets, each after a four-byte start code.</summary>
    private const int ParameterSetBytes = 13;

    /// <summary>The offset of the type-specific data length in a stream properties object.</summary>
    private const int TypeSpecificLengthAt = 24 + 40;

    /// <summary>The flag bit that marks an encrypted stream.</summary>
    private const int EncryptedBit = 0x8000;

    /// <summary>A type-specific data length that runs past the object.</summary>
    private const int TooLongSpecific = 1000;

    /// <summary>The bytes of a type-specific data that is too short for a picture stream.</summary>
    private const int ShortPictureData = 10;

    /// <summary>The bytes of a stream properties object larger than the reader accepts.</summary>
    private const int HugeObject = 2_000_000;

    /// <summary>The offset of the format data size in the type-specific data of a picture stream.</summary>
    private const int FormatSizeAt = 9;

    /// <summary>The offset of the extra byte count in a WAVEFORMATEX.</summary>
    private const int ExtraLengthAt = 16;

    /// <summary>The bytes of a stream properties object's data that are too short to hold the fixed part.</summary>
    private const int TooShortBody = 20;

    /// <summary>The identifier of a stream type this library does not expose.</summary>
    private static readonly Guid CommandMedia = new("59DACFC0-59E6-11D0-A3AC-00A0C90348F6");

    /// <summary>Checks the fields of an uncompressed sound stream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PcmSound_GivesTheFormat()
    {
        var read = Read(AudioStream(Number, PcmTag, Channels, Rate, Bytes, []));

        await Assert.That(Required.Value(read).Number).IsEqualTo(Number);
        var track = Required.Value(read.Value.Stream.Track);
        await Assert.That(track.Index).IsEqualTo(Track);
        await Assert.That(track.Kind).IsEqualTo(MediaTrackKind.Audio);
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Pcm);
        await Assert.That(track.SampleRate).IsEqualTo(Rate);
        await Assert.That(track.Channels).IsEqualTo(Channels);
        await Assert.That(track.BitsPerSample).IsEqualTo(Bits);
        await Assert.That(track.Configuration.Length).IsEqualTo(0);
        await Assert.That(read.Value.Stream.BytesPerSecond).IsEqualTo(Bytes);
    }

    /// <summary>Checks that AAC sound takes its AudioSpecificConfig, behind the samples-to-skip field, from the format's extra bytes.</summary>
    /// <param name="tag">The WAVE format tag.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AacTag)]
    [Arguments(MpegFourAacTag)]
    public async Task Read_AacSound_GivesTheAudioSpecificConfiguration(int tag)
    {
        byte[] specific = [0x12, 0x10];

        var track = Required.Value(Required.Value(Read(AudioStream(Number, tag, Channels, Rate, Bytes, specific))).Stream.Track);

        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Aac);
        await Assert.That(track.Configuration.Length).IsEqualTo(SkipLength + ConfigurationLength);
        await Assert.That(track.Configuration.Span[SkipLength..].ToArray()).IsEquivalentTo(specific);
    }

    /// <summary>Checks that AAC sound with no extra bytes has no configuration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_AacSoundWithoutExtraBytes_HasNoConfiguration()
    {
        var track = Required.Value(Required.Value(Read(AudioStream(Number, AacTag, Channels, Rate, Bytes, []))).Stream.Track);

        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Aac);
        await Assert.That(track.Configuration.Length).IsEqualTo(0);
    }

    /// <summary>Checks that sound the library does not decode is a track with no codec.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_WindowsMediaAudio_IsAnUnknownCodec()
    {
        var track = Required.Value(Required.Value(Read(AudioStream(Number, WmaTag, Channels, Rate, Bytes, []))).Stream.Track);

        await Assert.That(track.Kind).IsEqualTo(MediaTrackKind.Audio);
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Unknown);
    }

    /// <summary>Checks that a format with no extra bytes field, and one whose extra byte count runs past the format, give no extra bytes and the bytes there.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FormatWithoutOrWithTooLongExtraBytes_ClampsThem()
    {
        var plain = WaveFormat(AacTag, Channels, Rate, Bytes, []);
        var withoutExtraField = StreamObject(AsfGuids.AudioMedia, Number, plain[..WaveFileHeader.PcmSize], 0);
        byte[] specific = [0x12, 0x10];
        var longer = WaveFormat(AacTag, Channels, Rate, Bytes, specific);
        longer[ExtraLengthAt] = byte.MaxValue;
        var clamped = StreamObject(AsfGuids.AudioMedia, Number, longer, 0);

        var short16 = Required.Value(Required.Value(Read(withoutExtraField)).Stream.Track);
        var clampedTrack = Required.Value(Required.Value(Read(clamped)).Stream.Track);

        await Assert.That(short16.Configuration.Length).IsEqualTo(0);
        await Assert.That(clampedTrack.Configuration.Length).IsEqualTo(SkipLength + ConfigurationLength);
    }

    /// <summary>Checks that an encrypted stream is exposed with no codec.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EncryptedStreams_HaveNoCodec()
    {
        var sound = StreamObject(AsfGuids.AudioMedia, Number, WaveFormat(PcmTag, Channels, Rate, Bytes, []), EncryptedBit);
        var picture = StreamObject(AsfGuids.VideoMedia, Number, VideoFormat("MJPG", Width, Height, []), EncryptedBit);

        await Assert.That(Required.Value(Required.Value(Read(sound)).Stream.Track).Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(Required.Value(Required.Value(Read(picture)).Stream.Track).Codec).IsEqualTo(MediaCodec.Unknown);
        await Assert.That(Required.Value(Read(sound)).Number).IsEqualTo(Number);
    }

    /// <summary>Checks the codec, size and configuration of H.264 pictures whose parameter sets follow the format header with start codes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_H264Pictures_GiveTheParameterSets()
    {
        byte[] sets = [0, 0, 0, 1, 0x67, 0xAA, 0xBB, 0, 0, 0, 1, 0x68, 0xCC];

        var track = Required.Value(Required.Value(Read(VideoStream(Number, "H264", Width, Height, sets))).Stream.Track);

        await Assert.That(track.Kind).IsEqualTo(MediaTrackKind.Video);
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.H264);
        await Assert.That(track.Width).IsEqualTo(Width);
        await Assert.That(track.Height).IsEqualTo(Height);
        await Assert.That(track.Configuration.Length).IsEqualTo(ParameterSetBytes);
    }

    /// <summary>Checks that H.264 extra bytes with no sequence parameter set give no configuration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_H264WithoutASequenceParameterSet_HasNoConfiguration()
    {
        byte[] picture = [0, 0, 0, 1, 0x65, 0xAA];

        var track = Required.Value(Required.Value(Read(VideoStream(Number, "H264", Width, Height, picture))).Stream.Track);

        await Assert.That(track.Configuration.Length).IsEqualTo(0);
    }

    /// <summary>Checks which picture codecs take the bytes after the format header as their configuration.</summary>
    /// <param name="code">The compression code.</param>
    /// <param name="codec">The codec the code stands for.</param>
    /// <param name="keepsExtra">Whether the track's configuration is the extra bytes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("MPG2", MediaCodec.Mpeg2Video, true)]
    [Arguments("MJPG", MediaCodec.MotionJpeg, false)]
    [Arguments("VP6F", MediaCodec.Vp6Flash, false)]
    [Arguments("WMV3", MediaCodec.Unknown, true)]
    public async Task Read_PictureExtraBytes_AreTheConfigurationOnlyForSomeCodecs(string code, MediaCodec codec, bool keepsExtra)
    {
        byte[] extra = [1, 2, 3];

        var track = Required.Value(Required.Value(Read(VideoStream(Number, code, Width, Height, extra))).Stream.Track);

        await Assert.That(track.Codec).IsEqualTo(codec);
        await Assert.That(track.Configuration.ToArray()).IsEquivalentTo(keepsExtra ? extra : []);
    }

    /// <summary>Checks that rows stored top first, which a negative height marks, give the height's size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NegativeHeight_GivesItsMagnitude()
    {
        var track = Required.Value(Required.Value(Read(VideoStream(Number, "MJPG", Width, -Height, []))).Stream.Track);

        await Assert.That(track.Height).IsEqualTo(Height);
    }

    /// <summary>Checks that a negative width gives a width of 0.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NegativeWidth_GivesNone()
    {
        var track = Required.Value(Required.Value(Read(VideoStream(Number, "MJPG", -Width, Height, []))).Stream.Track);

        await Assert.That(track.Width).IsEqualTo(0);
    }

    /// <summary>Checks that streams of other types, and streams with damaged properties, are not exposed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_OtherTypesAndDamagedProperties_AreNotExposed()
    {
        var command = StreamObject(CommandMedia, Number, [], 0);
        var numberZero = StreamObject(AsfGuids.AudioMedia, 0, WaveFormat(PcmTag, Channels, Rate, Bytes, []), 0);
        var shortSound = StreamObject(AsfGuids.AudioMedia, Number, new byte[WaveFileHeader.PcmSize - 1], 0);
        var shortPicture = StreamObject(AsfGuids.VideoMedia, Number, new byte[ShortPictureData], 0);
        var shortHeader = VideoFormat("MJPG", Width, Height, []);
        shortHeader[FormatSizeAt] = (byte)(BitmapHeaderLength - 1);
        var shortBitmap = StreamObject(AsfGuids.VideoMedia, Number, shortHeader, 0);
        var overlong = StreamObject(AsfGuids.AudioMedia, Number, WaveFormat(PcmTag, Channels, Rate, Bytes, []), 0);
        overlong[TypeSpecificLengthAt] = byte.MaxValue;
        overlong[TypeSpecificLengthAt + 1] = (byte)(TooLongSpecific >> 8);
        var shortObject = AsfTestWriter.Object(AsfGuids.StreamProperties, new byte[TooShortBody]);

        await Assert.That(Read(command)).IsNull();
        await Assert.That(Read(numberZero)).IsNull();
        await Assert.That(Read(shortSound)).IsNull();
        await Assert.That(Read(shortPicture)).IsNull();
        await Assert.That(Read(shortBitmap)).IsNull();
        await Assert.That(Read(overlong)).IsNull();
        await Assert.That(Read(shortObject)).IsNull();
    }

    /// <summary>Checks that an object larger than the reader accepts is not read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ObjectLargerThanTheLimit_IsNotExposed()
    {
        var header = new AsfObjectHeader(AsfGuids.StreamProperties, 0, HugeObject);
        await using var stream = new MemoryStream(new byte[AsfObjectHeader.Length]);
        var window = new FileWindow(stream);

        await Assert.That(AsfStreamReader.Read(window, header, Track)).IsNull();
        window.Release();
    }

    /// <summary>Checks that an object whose bytes are not all in the file is not read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ObjectCutShortByTheFile_IsNotExposed()
    {
        var stream = AudioStream(Number, PcmTag, Channels, Rate, Bytes, []);
        var header = new AsfObjectHeader(AsfGuids.StreamProperties, 0, stream.Length);
        await using var cut = new MemoryStream(stream[..(stream.Length - 1)]);
        var window = new FileWindow(cut);

        await Assert.That(AsfStreamReader.Read(window, header, Track)).IsNull();
        window.Release();
    }

    /// <summary>Reads a stream properties object built by itself.</summary>
    /// <param name="stream">The object's bytes.</param>
    /// <returns>The stream, or <see langword="null"/> when it is not exposed.</returns>
    private static AsfStreamNumbered? Read(byte[] stream)
    {
        var file = new MemoryStream(stream);
        var window = new FileWindow(file);
        try
        {
            return AsfStreamReader.Read(window, Required.Value(AsfObjectHeader.Read(window, 0, window.Length)), Track);
        }
        finally
        {
            window.Release();
            file.Dispose();
        }
    }
}
