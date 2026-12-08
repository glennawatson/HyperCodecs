// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The video usability information the tests write into a sequence parameter set.</summary>
internal sealed class H264TestVideoUsabilityInformation
{
    /// <summary>The aspect ratio indicator that is followed by the aspect ratio itself.</summary>
    internal const int ExtendedAspect = 255;

    /// <summary>The bits of the aspect ratio indicator.</summary>
    private const int IndicatorBits = 8;

    /// <summary>A schedule count minus 1 that is far larger than any data that follows it.</summary>
    private const uint HugeCount = 1_000_000;

    /// <summary>The schedules of a hypothetical reference decoder that the tests write.</summary>
    private const int ScheduleCount = 2;

    /// <summary>The bits of the width or the height of an extended aspect ratio.</summary>
    private const int AspectBits = 16;

    /// <summary>The bits of the colour description.</summary>
    private const int ColourBits = 24;

    /// <summary>The bits of the video format and the full range flag.</summary>
    private const int FormatBits = 4;

    /// <summary>The bits of the timing fields, which are two numbers of 32 bits.</summary>
    private const int TimingWordBits = 32;

    /// <summary>The bits of the scales of a hypothetical reference decoder.</summary>
    private const int HypotheticalReferenceDecoderScaleBits = 8;

    /// <summary>The bits of the delay lengths of a hypothetical reference decoder.</summary>
    private const int HypotheticalReferenceDecoderLengthBits = 20;

    /// <summary>Gets or sets the aspect ratio indicator, or -1 for none.</summary>
    internal int AspectRatio { get; set; } = -1;

    /// <summary>Gets or sets a value indicating whether the overscan flag is present.</summary>
    internal bool Overscan { get; set; }

    /// <summary>Gets or sets a value indicating whether the video signal type is present.</summary>
    internal bool VideoSignal { get; set; }

    /// <summary>Gets or sets a value indicating whether the colour description is present in the video signal type.</summary>
    internal bool ColourDescription { get; set; }

    /// <summary>Gets or sets a value indicating whether the chroma sample locations are present.</summary>
    internal bool ChromaLocation { get; set; }

    /// <summary>Gets or sets a value indicating whether the timing information is present.</summary>
    internal bool Timing { get; set; }

    /// <summary>Gets or sets a value indicating whether the hypothetical reference decoder parameters of the network layer are present.</summary>
    internal bool NetworkAbstractionLayerHypotheticalReferenceDecoder { get; set; }

    /// <summary>Gets or sets a value indicating whether the hypothetical reference decoder parameters of the video coding layer are present.</summary>
    internal bool VideoCodingLayerHypotheticalReferenceDecoder { get; set; }

    /// <summary>Gets or sets the number of pictures that may be reordered, or -1 when there is no bitstream restriction.</summary>
    internal int ReorderFrames { get; set; } = -1;

    /// <summary>Gets or sets a value indicating whether the decoder model claims a schedule count far larger than the schedules written.</summary>
    internal bool HugeScheduleCount { get; set; }

    /// <summary>Gets or sets a value indicating whether the writer stops after the bitstream restriction flag, which leaves the numbers out.</summary>
    internal bool CutShort { get; set; }

    /// <summary>Writes the information.</summary>
    /// <param name="bits">The writer.</param>
    internal void Write(H264BitWriter bits)
    {
        WriteSignal(bits);
        bits.WriteFlag(Timing);
        if (Timing)
        {
            bits.WriteBits(1, TimingWordBits);
            bits.WriteBits(1, TimingWordBits);
            bits.WriteFlag(true);
        }

        bits.WriteFlag(NetworkAbstractionLayerHypotheticalReferenceDecoder);
        if (NetworkAbstractionLayerHypotheticalReferenceDecoder)
        {
            WriteHypotheticalReferenceDecoder(bits);
        }

        bits.WriteFlag(VideoCodingLayerHypotheticalReferenceDecoder);
        if (VideoCodingLayerHypotheticalReferenceDecoder)
        {
            WriteHypotheticalReferenceDecoder(bits);
        }

        if (NetworkAbstractionLayerHypotheticalReferenceDecoder || VideoCodingLayerHypotheticalReferenceDecoder)
        {
            bits.WriteFlag(false);
        }

        bits.WriteFlag(false);
        bits.WriteFlag(ReorderFrames >= 0);
        if (ReorderFrames < 0 || CutShort)
        {
            return;
        }

        bits.WriteFlag(true);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb((uint)ReorderFrames);
        bits.WriteUnsignedExponentialGolomb((uint)ReorderFrames);
    }

    /// <summary>Writes the first part: the aspect ratio, overscan, video signal type and chroma sample locations.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteSignal(H264BitWriter bits)
    {
        bits.WriteFlag(AspectRatio >= 0);
        if (AspectRatio >= 0)
        {
            bits.WriteBits((uint)AspectRatio, IndicatorBits);
            if (AspectRatio == ExtendedAspect)
            {
                bits.WriteBits(1, AspectBits);
                bits.WriteBits(1, AspectBits);
            }
        }

        bits.WriteFlag(Overscan);
        if (Overscan)
        {
            bits.WriteFlag(true);
        }

        bits.WriteFlag(VideoSignal);
        if (VideoSignal)
        {
            bits.WriteBits(0, FormatBits);
            bits.WriteFlag(ColourDescription);
            if (ColourDescription)
            {
                bits.WriteBits(0, ColourBits);
            }
        }

        bits.WriteFlag(ChromaLocation);
        if (!ChromaLocation)
        {
            return;
        }

        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(0);
    }

    /// <summary>Writes the parameters of a hypothetical reference decoder with two schedules.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteHypotheticalReferenceDecoder(H264BitWriter bits)
    {
        bits.WriteUnsignedExponentialGolomb(HugeScheduleCount ? HugeCount : 1);
        bits.WriteBits(0, HypotheticalReferenceDecoderScaleBits);
        for (var schedule = 0; schedule < ScheduleCount; schedule++)
        {
            bits.WriteUnsignedExponentialGolomb(0);
            bits.WriteUnsignedExponentialGolomb(0);
            bits.WriteFlag(false);
        }

        bits.WriteBits(0, HypotheticalReferenceDecoderLengthBits);
    }
}
