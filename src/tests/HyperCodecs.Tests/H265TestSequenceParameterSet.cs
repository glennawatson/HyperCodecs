// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The settings of an H.265 sequence parameter set the tests write, which is a 64 by 64 picture of 16 by 16 coding tree blocks unless they say otherwise.</summary>
internal sealed class H265TestSequenceParameterSet
{
    /// <summary>The number of flags in the range extension.</summary>
    internal const int RangeFlagCount = 9;

    /// <summary>The bits of the video parameter set number.</summary>
    private const int VideoParameterSetBits = 4;

    /// <summary>The bits of the number of sub-layers.</summary>
    private const int SubLayerBits = 3;

    /// <summary>The bits of the profile space, the tier and the profile number.</summary>
    private const int ProfileBits = 8;

    /// <summary>The bits of the profile compatibility, source and constraint flags.</summary>
    private const int ConstraintBits = 80;

    /// <summary>The bits of the level.</summary>
    private const int LevelBits = 8;

    /// <summary>The level the sets say: 3.1.</summary>
    private const int LevelValue = 93;

    /// <summary>The number of sub-layers the padding counts up to.</summary>
    private const int PaddedSubLayers = 8;

    /// <summary>The bits of the padding of one missing sub-layer.</summary>
    private const int PaddingBits = 2;

    /// <summary>The bits of the profile information of a sub-layer.</summary>
    private const int SubLayerProfileBits = ProfileBits + ConstraintBits;

    /// <summary>The offset of the coded picture order count size.</summary>
    private const int OrderBitsBase = 4;

    /// <summary>The offset of the coded smallest coding block size.</summary>
    private const int MinimumCodingBase = 3;

    /// <summary>The offset of the coded smallest transform block size.</summary>
    private const int MinimumTransformBase = 2;

    /// <summary>The bits of a size of the pulse code modulation settings.</summary>
    private const int PcmBits = 4;

    /// <summary>The bits of the extension flags after the first four.</summary>
    private const int ExtensionBits = 4;

    /// <summary>The coding tree block size the set starts with, as a power of two.</summary>
    private const int DefaultCodingTreeLog2 = 4;

    /// <summary>The largest transform block size the set starts with, as a power of two.</summary>
    private const int DefaultTransformLog2 = 4;

    /// <summary>The side of the picture the set starts with.</summary>
    private const int DefaultSide = 64;

    /// <summary>The bits of the picture order count the set starts with.</summary>
    private const int DefaultOrderBits = 8;

    /// <summary>The number of flags that follow the video usability information gate: the chroma format that has a separate plane flag.</summary>
    private const int FourFourFour = 3;

    /// <summary>The number of sides of the conformance window.</summary>
    private const int WindowSides = 4;

    /// <summary>The number of pictures between the long-term candidates that are used.</summary>
    private const int UsedEvery = 2;

    /// <summary>Gets or sets the number of sub-layers less one.</summary>
    internal int MaximumSubLayersMinus1 { get; set; }

    /// <summary>Gets or sets which sub-layers write their profile.</summary>
    internal bool[] SubLayerProfile { get; init; } = [];

    /// <summary>Gets or sets which sub-layers write their level.</summary>
    internal bool[] SubLayerLevel { get; init; } = [];

    /// <summary>Gets or sets the sequence parameter set number.</summary>
    internal int Identifier { get; set; }

    /// <summary>Gets or sets the chroma format.</summary>
    internal int ChromaFormat { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether the planes of a 4:4:4 picture are coded separately.</summary>
    internal bool SeparatePlanes { get; set; }

    /// <summary>Gets or sets the width.</summary>
    internal int Width { get; set; } = DefaultSide;

    /// <summary>Gets or sets the height.</summary>
    internal int Height { get; set; } = DefaultSide;

    /// <summary>Gets or sets a value indicating whether the conformance window is written, which then crops one unit from every side.</summary>
    internal bool Crop { get; set; }

    /// <summary>Gets or sets the luma bit depth less eight.</summary>
    internal int LumaDepthMinus8 { get; set; }

    /// <summary>Gets or sets the chroma bit depth less eight.</summary>
    internal int ChromaDepthMinus8 { get; set; }

    /// <summary>Gets or sets the bits of the picture order count.</summary>
    internal int OrderBits { get; set; } = DefaultOrderBits;

    /// <summary>Gets or sets a value indicating whether every sub-layer writes its buffer limits.</summary>
    internal bool OrderingForAllLayers { get; set; }

    /// <summary>Gets or sets the size of the coding tree block as a power of two.</summary>
    internal int CodingTreeLog2 { get; set; } = DefaultCodingTreeLog2;

    /// <summary>Gets or sets the largest transform block size as a power of two.</summary>
    internal int MaximumTransformLog2 { get; set; } = DefaultTransformLog2;

    /// <summary>Gets or sets the smallest coding block size as a power of two.</summary>
    internal int MinimumCodingLog2 { get; set; } = MinimumCodingBase;

    /// <summary>Gets or sets the smallest transform block size as a power of two.</summary>
    internal int MinimumTransformLog2 { get; set; } = MinimumTransformBase;

    /// <summary>Gets or sets a value indicating whether scaling lists are on.</summary>
    internal bool ScalingEnabled { get; set; }

    /// <summary>Gets or sets the scaling lists, or <see langword="null"/> to use the default lists.</summary>
    internal H265TestScalingLists? Scaling { get; set; }

    /// <summary>Gets or sets a value indicating whether asymmetric motion partitions are on.</summary>
    internal bool AsymmetricMotion { get; set; }

    /// <summary>Gets or sets a value indicating whether sample adaptive offset is on.</summary>
    internal bool SampleAdaptiveOffset { get; set; }

    /// <summary>Gets or sets the decoded picture buffer size less one.</summary>
    internal int BufferingMinus1 { get; set; } = 1;

    /// <summary>Gets or sets the number of pictures that may come before another in decoding order and after it in output order.</summary>
    internal int Reorder { get; set; }

    /// <summary>Gets or sets the maximum latency of a picture plus one, or 0 for no limit.</summary>
    internal int LatencyPlus1 { get; set; }

    /// <summary>Gets or sets a value indicating whether pulse code modulated blocks skip the loop filters.</summary>
    internal bool PcmLoopFilterDisabled { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether pulse code modulation is on.</summary>
    internal bool Pcm { get; set; }

    /// <summary>Gets or sets the short-term reference picture sets.</summary>
    internal H265TestReferencePictureSet[] ShortTermSets { get; init; } = [];

    /// <summary>Gets or sets a value indicating whether long-term reference pictures are on.</summary>
    internal bool LongTerm { get; set; }

    /// <summary>Gets or sets the number of long-term candidates.</summary>
    internal int LongTermCandidates { get; set; }

    /// <summary>Gets or sets a value indicating whether temporal motion vector prediction is on.</summary>
    internal bool TemporalMotion { get; set; }

    /// <summary>Gets or sets a value indicating whether strong intra smoothing is on.</summary>
    internal bool StrongIntraSmoothing { get; set; }

    /// <summary>Gets or sets the video usability information, or <see langword="null"/> for none.</summary>
    internal H265TestVideoUsability? Usability { get; set; }

    /// <summary>Gets or sets a value indicating whether the extension flags are written.</summary>
    internal bool Extension { get; set; }

    /// <summary>Gets or sets a value indicating whether the range extension is written.</summary>
    internal bool RangeExtension { get; set; }

    /// <summary>Gets or sets a value indicating whether the multilayer extension is written.</summary>
    internal bool MultilayerExtension { get; set; }

    /// <summary>Gets or sets a value indicating whether the 3D extension flag is set.</summary>
    internal bool Extension3d { get; set; }

    /// <summary>Gets or sets a value indicating whether the screen content extension flag is set.</summary>
    internal bool ScreenContentExtension { get; set; }

    /// <summary>Gets or sets the flags of the range extension.</summary>
    internal bool[] RangeFlags { get; init; } = new bool[RangeFlagCount];

    /// <summary>Writes the set, without its NAL unit header.</summary>
    /// <returns>The payload with its trailing bits.</returns>
    internal byte[] Build()
    {
        var bits = new H264BitWriter();
        bits.WriteBits(0, VideoParameterSetBits);
        bits.WriteBits((uint)MaximumSubLayersMinus1, SubLayerBits);
        bits.WriteFlag(true);
        WriteProfileTier(bits);
        bits.WriteUnsignedExponentialGolomb((uint)Identifier);
        bits.WriteUnsignedExponentialGolomb((uint)ChromaFormat);
        if (ChromaFormat == FourFourFour)
        {
            bits.WriteFlag(SeparatePlanes);
        }

        bits.WriteUnsignedExponentialGolomb((uint)Width);
        bits.WriteUnsignedExponentialGolomb((uint)Height);
        WriteCrop(bits);
        bits.WriteUnsignedExponentialGolomb((uint)LumaDepthMinus8);
        bits.WriteUnsignedExponentialGolomb((uint)ChromaDepthMinus8);
        bits.WriteUnsignedExponentialGolomb((uint)(OrderBits - OrderBitsBase));
        WriteOrdering(bits);
        WriteBlocks(bits);
        WriteToolFlags(bits);
        WriteReferenceSets(bits);
        WriteTail(bits);
        return bits.FinishWithStopBit();
    }

    /// <summary>Writes a run of zero bits.</summary>
    /// <param name="bits">The bit writer.</param>
    /// <param name="count">The number of bits.</param>
    private static void WriteZeros(H264BitWriter bits, int count)
    {
        for (var index = 0; index < count; index++)
        {
            bits.WriteFlag(false);
        }
    }

    /// <summary>Writes profile_tier_level().</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteProfileTier(H264BitWriter bits)
    {
        bits.WriteBits(1, ProfileBits);
        WriteZeros(bits, ConstraintBits);
        bits.WriteBits(LevelValue, LevelBits);
        for (var layer = 0; layer < MaximumSubLayersMinus1; layer++)
        {
            bits.WriteFlag(layer < SubLayerProfile.Length && SubLayerProfile[layer]);
            bits.WriteFlag(layer < SubLayerLevel.Length && SubLayerLevel[layer]);
        }

        if (MaximumSubLayersMinus1 > 0)
        {
            WriteZeros(bits, (PaddedSubLayers - MaximumSubLayersMinus1) * PaddingBits);
        }

        for (var layer = 0; layer < MaximumSubLayersMinus1; layer++)
        {
            if (layer < SubLayerProfile.Length && SubLayerProfile[layer])
            {
                WriteZeros(bits, SubLayerProfileBits);
            }

            if (layer < SubLayerLevel.Length && SubLayerLevel[layer])
            {
                WriteZeros(bits, LevelBits);
            }
        }
    }

    /// <summary>Writes the conformance window.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteCrop(H264BitWriter bits)
    {
        bits.WriteFlag(Crop);
        if (!Crop)
        {
            return;
        }

        for (var side = 0; side < WindowSides; side++)
        {
            bits.WriteUnsignedExponentialGolomb(1);
        }
    }

    /// <summary>Writes the buffer limits.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteOrdering(H264BitWriter bits)
    {
        bits.WriteFlag(OrderingForAllLayers);
        var count = OrderingForAllLayers ? MaximumSubLayersMinus1 + 1 : 1;
        for (var index = 0; index < count; index++)
        {
            bits.WriteUnsignedExponentialGolomb((uint)BufferingMinus1);
            bits.WriteUnsignedExponentialGolomb((uint)Reorder);
            bits.WriteUnsignedExponentialGolomb((uint)LatencyPlus1);
        }
    }

    /// <summary>Writes the block sizes.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteBlocks(H264BitWriter bits)
    {
        bits.WriteUnsignedExponentialGolomb((uint)(MinimumCodingLog2 - MinimumCodingBase));
        bits.WriteUnsignedExponentialGolomb((uint)(CodingTreeLog2 - MinimumCodingLog2));
        bits.WriteUnsignedExponentialGolomb((uint)(MinimumTransformLog2 - MinimumTransformBase));
        bits.WriteUnsignedExponentialGolomb((uint)(MaximumTransformLog2 - MinimumTransformLog2));
        bits.WriteUnsignedExponentialGolomb(1);
        bits.WriteUnsignedExponentialGolomb(1);
    }

    /// <summary>Writes the scaling lists, motion partitions, offset and pulse code modulation settings.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteToolFlags(H264BitWriter bits)
    {
        bits.WriteFlag(ScalingEnabled);
        if (ScalingEnabled)
        {
            bits.WriteFlag(Scaling is not null);
            Scaling?.Write(bits);
        }

        bits.WriteFlag(AsymmetricMotion);
        bits.WriteFlag(SampleAdaptiveOffset);
        bits.WriteFlag(Pcm);
        if (!Pcm)
        {
            return;
        }

        bits.WriteBits(1, PcmBits);
        bits.WriteBits(1, PcmBits);
        bits.WriteUnsignedExponentialGolomb(0);
        bits.WriteUnsignedExponentialGolomb(1);
        bits.WriteFlag(PcmLoopFilterDisabled);
    }

    /// <summary>Writes the short-term and long-term reference pictures.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteReferenceSets(H264BitWriter bits)
    {
        bits.WriteUnsignedExponentialGolomb((uint)ShortTermSets.Length);
        for (var index = 0; index < ShortTermSets.Length; index++)
        {
            ShortTermSets[index].Write(bits, index, ShortTermSets.Length);
        }

        bits.WriteFlag(LongTerm);
        if (!LongTerm)
        {
            return;
        }

        bits.WriteUnsignedExponentialGolomb((uint)LongTermCandidates);
        for (var index = 0; index < LongTermCandidates; index++)
        {
            bits.WriteBits((uint)index, OrderBits);
            bits.WriteFlag(index % UsedEvery == 0);
        }
    }

    /// <summary>Writes the motion prediction and smoothing flags, the usability information and the extensions.</summary>
    /// <param name="bits">The bit writer.</param>
    private void WriteTail(H264BitWriter bits)
    {
        bits.WriteFlag(TemporalMotion);
        bits.WriteFlag(StrongIntraSmoothing);
        bits.WriteFlag(Usability is not null);
        Usability?.Write(bits);
        bits.WriteFlag(Extension);
        if (!Extension)
        {
            return;
        }

        bits.WriteFlag(RangeExtension);
        bits.WriteFlag(MultilayerExtension);
        bits.WriteFlag(Extension3d);
        bits.WriteFlag(ScreenContentExtension);
        bits.WriteBits(0, ExtensionBits);
        if (RangeExtension)
        {
            foreach (var flag in RangeFlags)
            {
                bits.WriteFlag(flag);
            }
        }

        if (MultilayerExtension)
        {
            bits.WriteFlag(false);
        }
    }
}
