// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The settings of a sequence parameter set the tests write, 4:2:0 with 8 bits to a sample unless a High profile says otherwise.</summary>
internal sealed class H264TestSequenceParameterSet
{
    /// <summary>The profile of the Main profile.</summary>
    internal const int MainProfile = 77;

    /// <summary>The profile of the Extended profile.</summary>
    internal const int ExtendedProfile = 88;

    /// <summary>The profile of the High profile.</summary>
    internal const int HighProfile = 100;

    /// <summary>The profile of the High 4:4:4 Predictive profile.</summary>
    internal const int HighPredictiveProfile = 244;

    /// <summary>The number of fields, and so of map units, that make a frame when the stream may be interlaced.</summary>
    private const int FieldsPerFrame = 2;

    /// <summary>The level written into the set.</summary>
    private const int Level = 30;

    /// <summary>The bits that the minus 4 of the frame number and order count fields takes off.</summary>
    private const int FieldBitsBase = 4;

    /// <summary>The default log2 of the range of frame numbers.</summary>
    private const int DefaultFrameNumberBits = 4;

    /// <summary>The default log2 of the range of the order count least significant bits.</summary>
    private const int DefaultOrderBits = 8;

    /// <summary>The default number of reference frames.</summary>
    private const int DefaultReferenceFrames = 4;

    /// <summary>The default width in macroblocks.</summary>
    private const int DefaultWidth = 2;

    /// <summary>The default height in map units.</summary>
    private const int DefaultHeight = 2;

    /// <summary>The number of luma samples along the side of a macroblock.</summary>
    private const int MacroblockSize = 16;

    /// <summary>The bits of the profile, the constraint flags and the level.</summary>
    private const int ByteBits = 8;

    /// <summary>The reference indicator of parameter sets.</summary>
    private const int ParameterSetReference = 3;

    /// <summary>The chroma format of 4:4:4 video.</summary>
    private const int ChromaFormat444 = 3;

    /// <summary>The chroma format of 4:2:0 video.</summary>
    private const int ChromaFormat420 = 1;

    /// <summary>The bit depth coded as 0.</summary>
    private const int BaseBitDepth = 8;

    /// <summary>Gets or sets the profile indicator.</summary>
    internal int ProfileIndicator { get; set; } = MainProfile;

    /// <summary>Gets or sets the number of the set.</summary>
    internal int Identifier { get; set; }

    /// <summary>Gets or sets the chroma format, which is written for the High profiles.</summary>
    internal int ChromaFormat { get; set; } = ChromaFormat420;

    /// <summary>Gets or sets a value indicating whether the colour planes of 4:4:4 video are coded separately.</summary>
    internal bool SeparatePlanes { get; set; }

    /// <summary>Gets or sets the luma bit depth, which is written for the High profiles.</summary>
    internal int BitDepthLuma { get; set; } = BaseBitDepth;

    /// <summary>Gets or sets the chroma bit depth, which is written for the High profiles.</summary>
    internal int BitDepthChroma { get; set; } = BaseBitDepth;

    /// <summary>Gets or sets a value indicating whether direct prediction works on 8x8 blocks (direct_8x8_inference_flag); frames of progressive macroblocks may clear it.</summary>
    internal bool DirectEightByEightInference { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether lossless coding is on.</summary>
    internal bool Bypass { get; set; }

    /// <summary>Gets or sets what writes the scaling matrix of a High profile set, or <see langword="null"/> for none.</summary>
    internal Action<H264BitWriter>? ScalingMatrix { get; set; }

    /// <summary>Gets or sets the log2 of the range of frame numbers.</summary>
    internal int FrameNumberBits { get; set; } = DefaultFrameNumberBits;

    /// <summary>Gets or sets the picture order count type.</summary>
    internal int OrderType { get; set; }

    /// <summary>Gets or sets the log2 of the range of the order count least significant bits, for count type 0.</summary>
    internal int OrderBits { get; set; } = DefaultOrderBits;

    /// <summary>Gets or sets the offsets of the cycle of count type 1.</summary>
    internal List<int> OffsetsForReferenceFrames { get; } = [];

    /// <summary>Gets or sets the offset of count type 1 for pictures that are not references.</summary>
    internal int OffsetForNonReference { get; set; }

    /// <summary>Gets or sets the offset of count type 1 from the top to the bottom field.</summary>
    internal int OffsetForTopToBottom { get; set; }

    /// <summary>Gets or sets a value indicating whether the delta counts of count type 1 are absent from slice headers.</summary>
    internal bool DeltaAlwaysZero { get; set; }

    /// <summary>Gets or sets the number of entries of the cycle of count type 1 that is written, when it differs from the offsets given, or -1.</summary>
    internal int CycleCountOverride { get; set; } = -1;

    /// <summary>Gets or sets the number of reference frames.</summary>
    internal int MaxReferenceFrames { get; set; } = DefaultReferenceFrames;

    /// <summary>Gets or sets a value indicating whether gaps in the frame numbers are allowed.</summary>
    internal bool GapsAllowed { get; set; }

    /// <summary>Gets or sets the width in macroblocks.</summary>
    internal int WidthMacroblocks { get; set; } = DefaultWidth;

    /// <summary>Gets or sets the height in map units, which are macroblocks for progressive video and macroblock pairs for the rest.</summary>
    internal int HeightMapUnits { get; set; } = DefaultHeight;

    /// <summary>Gets or sets a value indicating whether every picture is a frame.</summary>
    internal bool FrameMacroblocksOnly { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether frames are coded as macroblock pairs.</summary>
    internal bool MacroblockAdaptiveFrameField { get; set; }

    /// <summary>Gets or sets the number of crop units cropped from the left.</summary>
    internal int CropLeft { get; set; }

    /// <summary>Gets or sets the number of crop units cropped from the right.</summary>
    internal int CropRight { get; set; }

    /// <summary>Gets or sets the number of crop units cropped from the top.</summary>
    internal int CropTop { get; set; }

    /// <summary>Gets or sets the number of 2 sample units cropped from the bottom.</summary>
    internal int CropBottom { get; set; }

    /// <summary>Gets or sets the video usability information, or <see langword="null"/> for none.</summary>
    internal H264TestVideoUsabilityInformation? VideoUsabilityInformation { get; set; }

    /// <summary>Gets the width in luma samples.</summary>
    internal int Width => WidthMacroblocks * MacroblockSize;

    /// <summary>Gets the height of a frame in luma samples.</summary>
    internal int Height => HeightMapUnits * (FrameMacroblocksOnly ? 1 : FieldsPerFrame) * MacroblockSize;

    /// <summary>Gets the number of macroblocks in a frame.</summary>
    internal int FrameMacroblocks => WidthMacroblocks * HeightMapUnits * (FrameMacroblocksOnly ? 1 : FieldsPerFrame);

    /// <summary>Writes the NAL unit of the set.</summary>
    /// <returns>The NAL unit.</returns>
    internal byte[] Build() => H264TestNetworkAbstractionLayer.Wrap(ParameterSetReference, H264TestNetworkAbstractionLayer.SequenceParameterSetType, BuildPayload());

    /// <summary>Writes the payload of the set, with its stop bit and without a NAL unit header.</summary>
    /// <returns>The payload.</returns>
    internal byte[] BuildPayload()
    {
        var bits = new H264BitWriter();
        bits.WriteBits((uint)ProfileIndicator, ByteBits);
        bits.WriteBits(0, ByteBits);
        bits.WriteBits(Level, ByteBits);
        bits.WriteUnsignedExponentialGolomb((uint)Identifier);
        if (ProfileIndicator >= HighProfile)
        {
            WriteColour(bits);
        }

        bits.WriteUnsignedExponentialGolomb((uint)(FrameNumberBits - FieldBitsBase));
        bits.WriteUnsignedExponentialGolomb((uint)OrderType);
        WriteOrderSettings(bits);
        bits.WriteUnsignedExponentialGolomb((uint)MaxReferenceFrames);
        bits.WriteFlag(GapsAllowed);
        bits.WriteUnsignedExponentialGolomb((uint)(WidthMacroblocks - 1));
        bits.WriteUnsignedExponentialGolomb((uint)(HeightMapUnits - 1));
        bits.WriteFlag(FrameMacroblocksOnly);
        if (!FrameMacroblocksOnly)
        {
            bits.WriteFlag(MacroblockAdaptiveFrameField);
        }

        bits.WriteFlag(DirectEightByEightInference);
        var cropped = (CropLeft | CropRight | CropTop | CropBottom) != 0;
        bits.WriteFlag(cropped);
        if (cropped)
        {
            bits.WriteUnsignedExponentialGolomb((uint)CropLeft);
            bits.WriteUnsignedExponentialGolomb((uint)CropRight);
            bits.WriteUnsignedExponentialGolomb((uint)CropTop);
            bits.WriteUnsignedExponentialGolomb((uint)CropBottom);
        }

        bits.WriteFlag(VideoUsabilityInformation is not null);
        VideoUsabilityInformation?.Write(bits);
        return bits.FinishWithStopBit();
    }

    /// <summary>Writes the fields the High profiles add: the chroma format, bit depths and scaling matrix.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteColour(H264BitWriter bits)
    {
        bits.WriteUnsignedExponentialGolomb((uint)ChromaFormat);
        if (ChromaFormat == ChromaFormat444)
        {
            bits.WriteFlag(SeparatePlanes);
        }

        bits.WriteUnsignedExponentialGolomb((uint)(BitDepthLuma - BaseBitDepth));
        bits.WriteUnsignedExponentialGolomb((uint)(BitDepthChroma - BaseBitDepth));
        bits.WriteFlag(Bypass);
        bits.WriteFlag(ScalingMatrix is not null);
        ScalingMatrix?.Invoke(bits);
    }

    /// <summary>Writes the fields that depend on the order count type.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteOrderSettings(H264BitWriter bits)
    {
        if (OrderType == 0)
        {
            bits.WriteUnsignedExponentialGolomb((uint)(OrderBits - FieldBitsBase));
            return;
        }

        if (OrderType != 1)
        {
            return;
        }

        bits.WriteFlag(DeltaAlwaysZero);
        bits.WriteSignedExponentialGolomb(OffsetForNonReference);
        bits.WriteSignedExponentialGolomb(OffsetForTopToBottom);
        bits.WriteUnsignedExponentialGolomb((uint)(CycleCountOverride >= 0 ? CycleCountOverride : OffsetsForReferenceFrames.Count));
        foreach (var offset in OffsetsForReferenceFrames)
        {
            bits.WriteSignedExponentialGolomb(offset);
        }
    }
}
