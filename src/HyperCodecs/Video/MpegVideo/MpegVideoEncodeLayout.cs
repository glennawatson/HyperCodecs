// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The progressive coded layout and VBV parameters of an encoded MPEG sequence.</summary>
/// <param name="Sequence">The coded picture grid and native chroma layout.</param>
/// <param name="Profile">The profile and video buffering information.</param>
internal readonly record struct MpegVideoEncodeLayout(MpegVideoSequence Sequence, MpegVideoEncodeProfile Profile)
{
    /// <summary>The maximum legal quantizer code in a slice.</summary>
    internal const int MaximumQuantizer = 31;

    /// <summary>The unit of the bit_rate field in bits per second.</summary>
    internal const int BitRateUnit = 400;

    /// <summary>The number of bytes in one VBV buffer unit.</summary>
    private const int BufferUnitBytes = 2048;

    /// <summary>The all-ones VBR bit_rate_value in an MPEG-1 sequence.</summary>
    private const int Mpeg1RateUnits = 0x3FFFF;

    /// <summary>The largest dimension that can be written in the base header.</summary>
    private const int MaximumMpeg1Dimension = 0xFFF;

    /// <summary>Gets the maximum payload per frame interval, excluding space for fixed sequence headers.</summary>
    internal int FrameBudget => Math.Min(
        Profile.BufferUnits * BufferUnitBytes,
        (int)((long)Profile.BitRate * Rate.Denominator / (Rate.Numerator * VideoFrame.ByteSampleBits))) - MpegVideoEncodeHeaders.SequenceOverhead;

    /// <summary>Gets the encoded bit rate field.</summary>
    internal int BitRateCode => Sequence.Mpeg2 ? Profile.BitRate / BitRateUnit : Mpeg1RateUnits;

    /// <summary>Gets the presentation frame rate.</summary>
    internal MpegVideoEncodeRate Rate => Sequence.FrameRate;

    /// <summary>Validates a frame and selects a profile that covers its format.</summary>
    /// <param name="frame">The first frame in the sequence.</param>
    /// <param name="options">The codec, frame rate and quantizer code.</param>
    /// <returns>The validated progressive sequence layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The requested frame layout, codec or quantizer is unsupported.</exception>
    internal static MpegVideoEncodeLayout Create(VideoFrame frame, in MpegVideoIntraOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Quantizer, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Quantizer, MaximumQuantizer, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(frame.Width, 1, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfLessThan(frame.Height, 1, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.BitsPerSample, VideoFrame.ByteSampleBits, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.HorizontalChromaShift, 1, nameof(frame));
        var mpeg2 = options.Codec switch
        {
            MediaCodec.Mpeg1Video => false,
            MediaCodec.Mpeg2Video => true,
            _ => throw new ArgumentOutOfRangeException(nameof(options), "The encoder needs an MPEG-1 or MPEG-2 video codec."),
        };

        var chroma = frame.VerticalChromaShift == 0 ? ChromaSampling.Yuv422 : ChromaSampling.Yuv420;
        var rate = MpegVideoEncodeRate.FromCode(options.FrameRate);
        var sequence = new MpegVideoSequence(frame.Width, frame.Height, chroma, true, mpeg2, mpeg2, rate);
        return new(sequence, mpeg2 ? SelectMpeg2Profile(sequence, rate) : SelectMpeg1Profile(sequence));
    }

    /// <summary>Selects the unbounded MPEG-1 syntax with the largest representable VBV buffer.</summary>
    /// <param name="sequence">The progressive MPEG-1 picture grid.</param>
    /// <returns>The header limits of the MPEG-1 sequence.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions or chroma layout do not fit the codec.</exception>
    private static MpegVideoEncodeProfile SelectMpeg1Profile(MpegVideoSequence sequence)
    {
        const int MaximumVideoBufferingVerifier = 0x3FF;
        const int MaximumSliceRows = 0xAF;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sequence.Width, MaximumMpeg1Dimension, nameof(sequence));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sequence.Rows, MaximumSliceRows, nameof(sequence));
        ArgumentOutOfRangeException.ThrowIfNotEqual(sequence.Chroma, ChromaSampling.Yuv420, nameof(sequence));
        return new(0, Mpeg1RateUnits * BitRateUnit, MaximumVideoBufferingVerifier);
    }

    /// <summary>Selects a single-layer MPEG-2 profile from the sampling and VBV limits in H.262 Tables 8-11 to 8-14.</summary>
    /// <param name="sequence">The coded luma grid and chroma format.</param>
    /// <param name="rate">The exact frame rate.</param>
    /// <returns>The suitable profile and its bit and buffer limits.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The layout exceeds the supported High level.</exception>
    private static MpegVideoEncodeProfile SelectMpeg2Profile(MpegVideoSequence sequence, MpegVideoEncodeRate rate)
    {
        const int HighWidth = 1920;
        const int HighHeight = 1088;
        const int HighSamplesPerSecond = 62_668_800;
        const int MainWidth = 720;
        const int MainHeight = 576;
        const int MainSamplesPerSecond = 10_368_000;
        const int MainFramesPerSecond = 30;
        const int Side = MpegVideoSequence.MacroblockSide;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sequence.Width, HighWidth, nameof(sequence));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sequence.Height, HighHeight, nameof(sequence));
        var sampleRateNumerator = (long)sequence.Columns * sequence.Rows * Side * Side * rate.Numerator;
        if (sampleRateNumerator > (long)HighSamplesPerSecond * rate.Denominator)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), "The encoded sequence exceeds the MPEG-2 High level sampling limits.");
        }

        if (sequence.Chroma == ChromaSampling.Yuv422)
        {
            return High422();
        }

        var mainLevel = sequence.Width <= MainWidth && sequence.Height <= MainHeight && rate.Numerator <= MainFramesPerSecond * rate.Denominator
            && sampleRateNumerator <= (long)MainSamplesPerSecond * rate.Denominator;
        return mainLevel ? Main420() : High420();
    }

    /// <summary>Gets the Main profile at Main level limits.</summary>
    /// <returns>The Main level code, bitrate and buffer size.</returns>
    private static MpegVideoEncodeProfile Main420()
    {
        const byte Profile = 0x48;
        const int BitRate = 15_000_000;
        const int Buffer = 112;
        return new(Profile, BitRate, Buffer);
    }

    /// <summary>Gets the Main profile at High level limits.</summary>
    /// <returns>The High level code, bitrate and buffer size.</returns>
    private static MpegVideoEncodeProfile High420()
    {
        const byte Profile = 0x44;
        const int BitRate = 80_000_000;
        const int Buffer = 597;
        return new(Profile, BitRate, Buffer);
    }

    /// <summary>Gets the 4:2:2 profile at High level limits.</summary>
    /// <returns>The High level code, bitrate and buffer size.</returns>
    private static MpegVideoEncodeProfile High422()
    {
        const byte Profile = 0x82;
        const int BitRate = 300_000_000;
        const int Buffer = 2880;
        return new(Profile, BitRate, Buffer);
    }
}
