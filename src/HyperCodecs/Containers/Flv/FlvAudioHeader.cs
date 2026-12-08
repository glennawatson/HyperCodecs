// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Flv;

/// <summary>The AudioTagHeader of an FLV audio tag, Adobe's Video File Format Specification version 10.1, section E.4.2.1.</summary>
/// <param name="Format">The SoundFormat code.</param>
/// <param name="RateCode">The SoundRate code: 0 for 5.5 kHz, 1 for 11 kHz, 2 for 22 kHz and 3 for 44 kHz.</param>
/// <param name="SixteenBit">Whether uncompressed samples are 16 bits rather than 8.</param>
/// <param name="Stereo">Whether there are two channels.</param>
/// <param name="PacketType">For AAC, 0 for the AudioSpecificConfig and 1 for a raw frame; otherwise 1.</param>
internal readonly record struct FlvAudioHeader(int Format, int RateCode, bool SixteenBit, bool Stereo, int PacketType)
{
    /// <summary>The bytes of the AAC header: the common byte and the packet type.</summary>
    internal const int AacHeaderLength = 2;

    /// <summary>The SoundFormat of AAC.</summary>
    internal const int AacFormat = 10;

    /// <summary>The AAC packet type of the AudioSpecificConfig.</summary>
    internal const int ConfigurationPacket = 0;

    /// <summary>The SoundFormat of platform-endian linear PCM.</summary>
    private const int PlatformPcmFormat = 0;

    /// <summary>The SoundFormat of MP3.</summary>
    private const int Mp3Format = 2;

    /// <summary>The SoundFormat of little-endian linear PCM.</summary>
    private const int LittleEndianPcmFormat = 3;

    /// <summary>The SoundFormat of G.711 A-law.</summary>
    private const int ALawFormat = 7;

    /// <summary>The SoundFormat of G.711 mu-law.</summary>
    private const int MuLawFormat = 8;

    /// <summary>The SoundFormat of MP3 at 8 kHz.</summary>
    private const int Mp3EightKilohertzFormat = 14;

    /// <summary>The sample rate of the narrowband formats, which SoundRate cannot express.</summary>
    private const int NarrowbandRate = 8_000;

    /// <summary>The bits of the format field's shift.</summary>
    private const int FormatShift = 4;

    /// <summary>The shift of the rate field.</summary>
    private const int RateShift = 2;

    /// <summary>The mask of the rate field after its shift.</summary>
    private const int RateMask = 0b11;

    /// <summary>The bit of the sample size field.</summary>
    private const int SixteenBitFlag = 0b10;

    /// <summary>The 8-bit sample width.</summary>
    private const int ByteSampleBits = 8;

    /// <summary>Gets the bytes before the codec's own data.</summary>
    internal int HeaderLength => Format == AacFormat ? AacHeaderLength : 1;

    /// <summary>Gets whether the tag carries sound rather than a configuration.</summary>
    internal bool HoldsSound => Format != AacFormat || PacketType != ConfigurationPacket;

    /// <summary>Gets the codec this library uses for the format, or <see cref="MediaCodec.Unknown"/> for ADPCM, Nellymoser, Speex and device sound.</summary>
    internal MediaCodec Codec => Format switch
    {
        PlatformPcmFormat or LittleEndianPcmFormat => MediaCodec.Pcm,
        Mp3Format or Mp3EightKilohertzFormat => MediaCodec.Mp3,
        AacFormat => MediaCodec.Aac,
        ALawFormat => MediaCodec.ALaw,
        MuLawFormat => MediaCodec.MuLaw,
        _ => MediaCodec.Unknown,
    };

    /// <summary>Gets the samples a second each channel carries.</summary>
    internal int SampleRate => Format is Mp3EightKilohertzFormat or ALawFormat or MuLawFormat ? NarrowbandRate : RateFor(RateCode);

    /// <summary>Gets the number of channels.</summary>
    internal int Channels => Stereo ? 1 + 1 : 1;

    /// <summary>Gets the bits in each uncompressed sample, or 0 for a compressed format.</summary>
    internal int BitsPerSample => Codec switch
    {
        MediaCodec.Pcm => SixteenBit ? ByteSampleBits + ByteSampleBits : ByteSampleBits,
        MediaCodec.ALaw or MediaCodec.MuLaw => ByteSampleBits,
        _ => 0,
    };

    /// <summary>Reads the header from the start of the tag's data.</summary>
    /// <param name="data">The tag data.</param>
    /// <returns>The header, or null when the data is too short.</returns>
    internal static FlvAudioHeader? Read(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return null;
        }

        var format = data[0] >> FormatShift;
        if (format == AacFormat && data.Length < AacHeaderLength)
        {
            return null;
        }

        var packetType = format == AacFormat ? data[1] : 1;
        return new(format, (data[0] >> RateShift) & RateMask, (data[0] & SixteenBitFlag) != 0, (data[0] & 1) != 0, packetType);
    }

    /// <summary>Maps the SoundRate code to the rate Flash Player plays it at.</summary>
    /// <param name="code">The two-bit code.</param>
    /// <returns>The sample rate.</returns>
    private static int RateFor(int code)
    {
        const int EleventhRate = 5_512;
        const int QuarterRate = 11_025;
        const int HalfRate = 22_050;
        const int CompactDiscRate = 44_100;
        const int HalfRateCode = 2;
        return code switch
        {
            0 => EleventhRate,
            1 => QuarterRate,
            HalfRateCode => HalfRate,
            _ => CompactDiscRate,
        };
    }
}
