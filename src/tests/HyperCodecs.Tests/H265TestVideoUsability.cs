// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The video usability information the tests write into an H.265 sequence parameter set.</summary>
internal sealed class H265TestVideoUsability
{
    /// <summary>The aspect ratio indicator that is followed by the aspect ratio itself.</summary>
    internal const int ExtendedAspect = 255;

    /// <summary>The bits of the aspect ratio indicator.</summary>
    private const int IndicatorBits = 8;

    /// <summary>The bits of the width or the height of an extended aspect ratio.</summary>
    private const int AspectBits = 16;

    /// <summary>The bits of the video format.</summary>
    private const int FormatBits = 3;

    /// <summary>The bits of the colour description.</summary>
    private const int ColourBits = 24;

    /// <summary>The bits of the timing fields.</summary>
    private const int TimingBits = 64;

    /// <summary>The bits of the sub-picture parameters.</summary>
    private const int SubPictureBits = 19;

    /// <summary>The bits of the scales of the hypothetical reference decoder.</summary>
    private const int ScaleBits = 8;

    /// <summary>The bits of the sub-picture scale.</summary>
    private const int SubPictureScaleBits = 4;

    /// <summary>The bits of the delay lengths.</summary>
    private const int DelayBits = 15;

    /// <summary>The numbers of the default display window.</summary>
    private const int WindowNumbers = 4;

    /// <summary>The bits of the flags that follow the chroma location.</summary>
    private const int FieldFlags = 3;

    /// <summary>The flags of the bitstream restriction.</summary>
    private const int RestrictionFlags = 3;

    /// <summary>The numbers of the bitstream restriction.</summary>
    private const int RestrictionNumbers = 5;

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

    /// <summary>Gets or sets a value indicating whether the default display window is present.</summary>
    internal bool DisplayWindow { get; set; }

    /// <summary>Gets or sets a value indicating whether the timing information is present.</summary>
    internal bool Timing { get; set; }

    /// <summary>Gets or sets a value indicating whether the timing information has a picture order count proportional to time.</summary>
    internal bool ProportionalOrderCount { get; set; }

    /// <summary>Gets or sets a value indicating whether the hypothetical reference decoder parameters are present.</summary>
    internal bool Decoder { get; set; }

    /// <summary>Gets or sets a value indicating whether the network layer buffering parameters are present.</summary>
    internal bool NetworkBuffering { get; set; }

    /// <summary>Gets or sets a value indicating whether the video layer buffering parameters are present.</summary>
    internal bool VideoBuffering { get; set; }

    /// <summary>Gets or sets a value indicating whether the sub-picture parameters are present.</summary>
    internal bool SubPicture { get; set; }

    /// <summary>Gets or sets a value indicating whether each sub-layer has a fixed picture rate in general.</summary>
    internal bool FixedGeneral { get; set; }

    /// <summary>Gets or sets a value indicating whether each sub-layer has a fixed picture rate in the coded video sequence.</summary>
    internal bool FixedWithinSequence { get; set; }

    /// <summary>Gets or sets a value indicating whether each sub-layer has low delay.</summary>
    internal bool LowDelay { get; set; }

    /// <summary>Gets or sets the number of sub-layers the stream has less one.</summary>
    internal int MaximumSubLayersMinus1 { get; set; }

    /// <summary>Gets or sets the number of buffer schedules of each sub-layer less one.</summary>
    internal int ScheduleCountMinus1 { get; set; }

    /// <summary>Gets or sets a value indicating whether the bitstream restriction is present.</summary>
    internal bool Restriction { get; set; }

    /// <summary>Writes the video usability information.</summary>
    /// <param name="bits">The bit writer.</param>
    internal void Write(H264BitWriter bits)
    {
        WriteAspect(bits);
        bits.WriteFlag(Overscan);
        if (Overscan)
        {
            bits.WriteFlag(true);
        }

        WriteSignalType(bits);
        bits.WriteFlag(ChromaLocation);
        if (ChromaLocation)
        {
            bits.WriteUnsignedExponentialGolomb(0);
            bits.WriteUnsignedExponentialGolomb(0);
        }

        bits.WriteBits(0, FieldFlags);
        WriteNumbers(bits, DisplayWindow, WindowNumbers);
        WriteTiming(bits);
        WriteNumbers(bits, Restriction, RestrictionNumbers, RestrictionFlags);
    }

    /// <summary>Writes the optional flag, its leading flags and then unsigned numbers.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="present">Whether the field is present.</param>
    /// <param name="count">The unsigned numbers.</param>
    /// <param name="flags">The flags between the presence flag and the numbers.</param>
    private static void WriteNumbers(H264BitWriter bits, bool present, int count, int flags = 0)
    {
        bits.WriteFlag(present);
        if (!present)
        {
            return;
        }

        bits.WriteBits(0, flags);
        for (var index = 0; index < count; index++)
        {
            bits.WriteUnsignedExponentialGolomb(0);
        }
    }

    /// <summary>Writes a run of zero bits.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="count">The number of bits.</param>
    private static void WriteZeroBits(H264BitWriter bits, int count)
    {
        for (var index = 0; index < count; index++)
        {
            bits.WriteFlag(false);
        }
    }

    /// <summary>Writes the aspect ratio.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteAspect(H264BitWriter bits)
    {
        bits.WriteFlag(AspectRatio >= 0);
        if (AspectRatio < 0)
        {
            return;
        }

        bits.WriteBits((uint)AspectRatio, IndicatorBits);
        if (AspectRatio != ExtendedAspect)
        {
            return;
        }

        bits.WriteBits(1, AspectBits);
        bits.WriteBits(1, AspectBits);
    }

    /// <summary>Writes the video signal type.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteSignalType(H264BitWriter bits)
    {
        bits.WriteFlag(VideoSignal);
        if (!VideoSignal)
        {
            return;
        }

        bits.WriteBits(0, FormatBits);
        bits.WriteFlag(false);
        bits.WriteFlag(ColourDescription);
        if (ColourDescription)
        {
            bits.WriteBits(0, ColourBits);
        }
    }

    /// <summary>Writes the timing information.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteTiming(H264BitWriter bits)
    {
        bits.WriteFlag(Timing);
        if (!Timing)
        {
            return;
        }

        WriteZeroBits(bits, TimingBits);
        bits.WriteFlag(ProportionalOrderCount);
        if (ProportionalOrderCount)
        {
            bits.WriteUnsignedExponentialGolomb(0);
        }

        bits.WriteFlag(Decoder);
        if (Decoder)
        {
            WriteDecoder(bits);
        }
    }

    /// <summary>Writes the hypothetical reference decoder parameters.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteDecoder(H264BitWriter bits)
    {
        bits.WriteFlag(NetworkBuffering);
        bits.WriteFlag(VideoBuffering);
        if (NetworkBuffering || VideoBuffering)
        {
            bits.WriteFlag(SubPicture);
            if (SubPicture)
            {
                WriteZeroBits(bits, SubPictureBits);
            }

            WriteZeroBits(bits, ScaleBits);
            if (SubPicture)
            {
                WriteZeroBits(bits, SubPictureScaleBits);
            }

            WriteZeroBits(bits, DelayBits);
        }

        for (var layer = 0; layer <= MaximumSubLayersMinus1; layer++)
        {
            WriteSubLayer(bits);
        }
    }

    /// <summary>Writes the parameters of one sub-layer.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteSubLayer(H264BitWriter bits)
    {
        bits.WriteFlag(FixedGeneral);
        if (!FixedGeneral)
        {
            bits.WriteFlag(FixedWithinSequence);
        }

        var fixedRate = FixedGeneral || FixedWithinSequence;
        if (fixedRate)
        {
            bits.WriteUnsignedExponentialGolomb(0);
        }
        else
        {
            bits.WriteFlag(LowDelay);
        }

        var count = 1;
        if (!(!fixedRate && LowDelay))
        {
            bits.WriteUnsignedExponentialGolomb((uint)ScheduleCountMinus1);
            count += ScheduleCountMinus1;
        }

        var passes = (NetworkBuffering ? 1 : 0) + (VideoBuffering ? 1 : 0);
        for (var pass = 0; pass < passes; pass++)
        {
            WriteSchedules(bits, count);
        }
    }

    /// <summary>Writes the schedules of one pass.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="count">The number of schedules.</param>
    private void WriteSchedules(H264BitWriter bits, int count)
    {
        for (var index = 0; index < count; index++)
        {
            bits.WriteUnsignedExponentialGolomb(0);
            bits.WriteUnsignedExponentialGolomb(0);
            if (SubPicture)
            {
                bits.WriteUnsignedExponentialGolomb(0);
                bits.WriteUnsignedExponentialGolomb(0);
            }

            bits.WriteFlag(false);
        }
    }
}
