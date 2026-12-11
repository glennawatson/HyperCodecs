// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.H265;

namespace HyperCodecs.Platform.Video.VaApi;

/// <summary>Writes the fields of the H.265 buffers of VA-API that come straight from the parameter sets and slice headers.</summary>
internal static class VaH265Writer
{
    /// <summary>The flag of a picture that is a long-term reference.</summary>
    internal const uint LongTermFlag = 0x8;

    /// <summary>The flag of a picture in the reference picture set before the current picture.</summary>
    internal const uint ShortTermCurrentBeforeFlag = 0x10;

    /// <summary>The flag of a picture in the reference picture set after the current picture.</summary>
    internal const uint ShortTermCurrentAfterFlag = 0x20;

    /// <summary>The flag of a picture in the long-term reference picture set.</summary>
    internal const uint LongTermCurrentFlag = 0x40;

    /// <summary>The reference list entry that means no picture.</summary>
    internal const byte NoReference = 0xFF;

    /// <summary>The bit depth the hardware path reads.</summary>
    private const int EightBits = 8;

    /// <summary>The mask of a field two bits wide.</summary>
    private const int TwoBitMask = 3;

    /// <summary>The mask of the NAL unit type in the first byte of the NAL unit header, after the shift.</summary>
    private const int NetworkAbstractionLayerTypeMask = 0x3F;

    /// <summary>The value the byte after a pair of zero bytes has when it is an emulation prevention byte.</summary>
    private const byte EmulationPrevention = 3;

    /// <summary>The zero bytes that make the next byte an emulation prevention byte.</summary>
    private const int ZerosBeforePrevention = 2;

    /// <summary>The Cb and Cr weights of one reference list entry.</summary>
    private const int ChromaComponents = 2;

    /// <summary>The value five less than which the number of merge candidates is stored.</summary>
    private const int MergeCandidateBase = 5;

    /// <summary>The offset the smallest coding block size is stored relative to, as a base 2 logarithm.</summary>
    private const int MinimumCodingBlockBase = 3;

    /// <summary>The offset the smallest transform block size is stored relative to, as a base 2 logarithm.</summary>
    private const int MinimumTransformBlockBase = 2;

    /// <summary>The offset the size of the picture order count lsb is stored relative to, as a base 2 logarithm.</summary>
    private const int PictureOrderCountBase = 4;

    /// <summary>The tiles at the end of a row or column whose size follows from the others.</summary>
    private const int ImpliedTiles = 2;

    /// <summary>The bit positions of the picture fields word, in the order the structure lists them.</summary>
    private const int PcmBit = 3;

    /// <summary>The bit of the scaling list flag.</summary>
    private const int ScalingBit = 4;

    /// <summary>The bit of the transform skip flag.</summary>
    private const int TransformSkipBit = 5;

    /// <summary>The bit of the asymmetric motion partition flag.</summary>
    private const int AsymmetricMotionPartitionsBit = 6;

    /// <summary>The bit of the strong intra smoothing flag.</summary>
    private const int StrongSmoothingBit = 7;

    /// <summary>The bit of the sign data hiding flag.</summary>
    private const int SignHidingBit = 8;

    /// <summary>The bit of the constrained intra prediction flag.</summary>
    private const int ConstrainedIntraBit = 9;

    /// <summary>The bit of the coding unit quantiser delta flag.</summary>
    private const int CodingUnitQuantiserDeltaBit = 10;

    /// <summary>The bit of the weighted prediction flag.</summary>
    private const int WeightedPredictionBit = 11;

    /// <summary>The bit of the weighted bi-prediction flag.</summary>
    private const int WeightedBidirectionalPredictionBit = 12;

    /// <summary>The bit of the transquant bypass flag.</summary>
    private const int BypassBit = 13;

    /// <summary>The bit of the tiles flag.</summary>
    private const int TilesBit = 14;

    /// <summary>The bit of the entropy coding sync flag.</summary>
    private const int SynchronisationBit = 15;

    /// <summary>The bit of the loop filter across slices flag.</summary>
    private const int AcrossSlicesBit = 16;

    /// <summary>The bit of the loop filter across tiles flag.</summary>
    private const int AcrossTilesBit = 17;

    /// <summary>The bit of the pulse code modulation loop filter flag.</summary>
    private const int PcmLoopFilterBit = 18;

    /// <summary>The bit of the no picture reordering flag.</summary>
    private const int NoReorderingBit = 19;

    /// <summary>Turns a flag into a bit.</summary>
    /// <param name="flag">The flag.</param>
    /// <returns>1 or 0.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Bit(bool flag) => flag ? 1U : 0U;

    /// <summary>Finds whether the hardware path reads a stream: 8 bit 4:2:0 without scaling lists or range extensions, which the C# decoder also reads.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns><see langword="true"/> when the stream is supported.</returns>
    internal static bool IsSupported(H265SequenceParameterSet sequenceParameterSet)
    {
        ArgumentNullException.ThrowIfNull(sequenceParameterSet);
        return sequenceParameterSet.ChromaFormat == 1 && sequenceParameterSet.BitDepthLuma == EightBits && sequenceParameterSet.BitDepthChroma == EightBits && sequenceParameterSet.Scaling is null
            && !UsesRangeTools(sequenceParameterSet.Range);
    }

    /// <summary>Packs the picture fields of the picture parameters.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The word.</returns>
    internal static uint PictureFields(H265SequenceParameterSet sequenceParameterSet, H265PictureParameterSet pictureParameterSet) =>
        (uint)(sequenceParameterSet.ChromaFormat & TwoBitMask)
        | (Bit(sequenceParameterSet.Pcm.Enabled) << PcmBit)
        | (Bit(sequenceParameterSet.Scaling is not null) << ScalingBit)
        | (Bit(pictureParameterSet.Flags.TransformSkip) << TransformSkipBit)
        | (Bit(sequenceParameterSet.Tools.AsymmetricMotionPartitionEnabled) << AsymmetricMotionPartitionsBit)
        | (Bit(sequenceParameterSet.Tools.StrongIntraSmoothing) << StrongSmoothingBit)
        | (Bit(pictureParameterSet.Flags.SignDataHiding) << SignHidingBit)
        | (Bit(pictureParameterSet.Flags.ConstrainedIntraPrediction) << ConstrainedIntraBit)
        | (Bit(pictureParameterSet.Quantization.CodingUnitQuantiserDeltaEnabled) << CodingUnitQuantiserDeltaBit)
        | (Bit(pictureParameterSet.Flags.WeightedPrediction) << WeightedPredictionBit)
        | (Bit(pictureParameterSet.Flags.WeightedBidirectionalPrediction) << WeightedBidirectionalPredictionBit)
        | (Bit(pictureParameterSet.Flags.TransformQuantizationBypass) << BypassBit)
        | (Bit(pictureParameterSet.Tiles.Enabled) << TilesBit)
        | (Bit(pictureParameterSet.Flags.EntropyCodingSync) << SynchronisationBit)
        | (Bit(pictureParameterSet.Flags.LoopFilterAcrossSlices) << AcrossSlicesBit)
        | (Bit(pictureParameterSet.Tiles.LoopFilterAcrossTiles) << AcrossTilesBit)
        | (Bit(sequenceParameterSet.Pcm.LoopFilterDisabled) << PcmLoopFilterBit)
        | (Bit(sequenceParameterSet.Ordering.MaximumNumberReorder == 0) << NoReorderingBit);

    /// <summary>Packs the slice parsing fields of the picture parameters.</summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The word.</returns>
    internal static uint ParsingFields(in H265HardwarePicture picture)
    {
        var sequenceParameterSet = picture.SequenceParameterSet;
        var pictureParameterSet = picture.PictureParameterSet;
        var type = (picture.Bytes.Span[picture.Slices[0].Offset] >> 1) & NetworkAbstractionLayerTypeMask;
        var allIntra = true;
        foreach (var slice in picture.Slices)
        {
            allIntra &= slice.Header.SliceType == H265SliceType.I;
        }

        return Bit(pictureParameterSet.Flags.ListsModificationPresent)
            | (Bit(sequenceParameterSet.LongTerm.Present) << 1)
            | (Bit(sequenceParameterSet.Tools.TemporalMotionVectorPredictorEnabled) << 2)
            | (Bit(pictureParameterSet.Flags.CabacInitializationPresent) << 3)
            | (Bit(pictureParameterSet.Flags.OutputFlagPresent) << 4)
            | (Bit(pictureParameterSet.Flags.DependentSlices) << 5)
            | (Bit(pictureParameterSet.Flags.SliceChromaQuantiserOffsetsPresent) << 6)
            | (Bit(sequenceParameterSet.Tools.SampleAdaptiveOffsetEnabled) << 7)
            | (Bit(pictureParameterSet.Deblocking.OverrideEnabled) << 8)
            | (Bit(pictureParameterSet.Deblocking.Disabled) << 9)
            | (Bit(pictureParameterSet.Flags.SliceHeaderExtensionPresent) << 10)
            | (Bit(H265NetworkAbstractionLayer.IsIntraRandomAccessPoint(type)) << 11)
            | (Bit(H265NetworkAbstractionLayer.IsInstantaneousDecodingRefresh(type)) << 12)
            | (Bit(allIntra) << 13);
    }

    /// <summary>Counts the emulation prevention bytes in the start of a NAL unit, up to the byte where the slice data begins once those bytes are removed.</summary>
    /// <param name="networkAbstractionLayer">The NAL unit as it was in the stream.</param>
    /// <param name="dataStart">The offset of the slice data counted without emulation prevention bytes, from the start of the NAL unit.</param>
    /// <returns>The number of emulation prevention bytes before the slice data.</returns>
    internal static int CountPreventionBytes(ReadOnlySpan<byte> networkAbstractionLayer, int dataStart)
    {
        var count = 0;
        var kept = 0;
        var zeros = 0;
        foreach (var value in networkAbstractionLayer)
        {
            if (kept >= dataStart)
            {
                break;
            }

            if (zeros >= ZerosBeforePrevention && value == EmulationPrevention)
            {
                count++;
                zeros = 0;
                continue;
            }

            kept++;
            zeros = value == 0 ? zeros + 1 : 0;
        }

        return count;
    }

    /// <summary>Gets the flags that tell how the current picture uses a reference picture.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="set">The reference picture set of the current picture.</param>
    /// <returns>The flags.</returns>
    internal static uint ReferenceFlags(H265Picture reference, H265ReferencePictureSet set)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(set);
        return (reference.IsLongTerm ? LongTermFlag : 0)
            | (set.ShortTermCurrentBefore.Contains(reference) ? ShortTermCurrentBeforeFlag : 0)
            | (set.ShortTermCurrentAfter.Contains(reference) ? ShortTermCurrentAfterFlag : 0)
            | (set.LongTermCurrent.Contains(reference) ? LongTermCurrentFlag : 0);
    }

    /// <summary>Writes the parameters that come from the sequence parameter set.</summary>
    /// <param name="block">The picture parameter buffer.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    internal static void WriteSequenceParameters(VaBlock block, H265SequenceParameterSet sequenceParameterSet)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(sequenceParameterSet);
        var sizes = sequenceParameterSet.Blocks;
        block.Set(VaH265Layout.Width, (ushort)sequenceParameterSet.Width);
        block.Set(VaH265Layout.Height, (ushort)sequenceParameterSet.Height);
        block.Set(VaH265Layout.MaximumDecodedPictureBufferingMinus1, (byte)(sequenceParameterSet.Ordering.MaximumDecodedPictureBuffering - 1));
        block.Set(VaH265Layout.PcmBitDepthLumaMinus1, (byte)Math.Max(sequenceParameterSet.Pcm.BitDepthLuma - 1, 0));
        block.Set(VaH265Layout.PcmBitDepthChromaMinus1, (byte)Math.Max(sequenceParameterSet.Pcm.BitDepthChroma - 1, 0));
        block.Set(VaH265Layout.Logarithm2MinimumCodingBlockMinus3, (byte)(sizes.MinimumCodingBlockLog2 - MinimumCodingBlockBase));
        block.Set(VaH265Layout.Logarithm2DifferenceMaximumMinimumCodingBlock, (byte)(sizes.CodingTreeBlockLog2 - sizes.MinimumCodingBlockLog2));
        block.Set(VaH265Layout.Logarithm2MinimumTransformBlockMinus2, (byte)(sizes.MinimumTransformBlockLog2 - MinimumTransformBlockBase));
        block.Set(VaH265Layout.Logarithm2DifferenceMaximumMinimumTransformBlock, (byte)(sizes.MaximumTransformBlockLog2 - sizes.MinimumTransformBlockLog2));
        block.Set(VaH265Layout.Logarithm2MinimumPcmCodingBlockMinus3, (byte)(sequenceParameterSet.Pcm.Enabled ? sequenceParameterSet.Pcm.MinimumCodingBlockLog2 - MinimumCodingBlockBase : 0));
        var pcmDifference = sequenceParameterSet.Pcm.Enabled ? sequenceParameterSet.Pcm.MaximumCodingBlockLog2 - sequenceParameterSet.Pcm.MinimumCodingBlockLog2 : 0;
        block.Set(VaH265Layout.Logarithm2DifferenceMaximumMinimumPcmCodingBlock, (byte)pcmDifference);
        block.Set(VaH265Layout.MaximumTransformHierarchyDepthIntra, (byte)sizes.MaximumDepthIntra);
        block.Set(VaH265Layout.MaximumTransformHierarchyDepthInter, (byte)sizes.MaximumDepthInter);
        block.Set(VaH265Layout.Logarithm2MaximumPictureOrderCountLeastSignificantBitsMinus4, (byte)(sequenceParameterSet.Log2MaximumPictureOrderCountLeastSignificantBits - PictureOrderCountBase));
        block.Set(VaH265Layout.NumberShortTermReferencePictureSets, (byte)sequenceParameterSet.ShortTermSets.Count);
        var longTermPictures = sequenceParameterSet.LongTerm.Present ? sequenceParameterSet.LongTerm.PictureOrderCountLeastSignificantBits.Length : 0;
        block.Set(VaH265Layout.NumberLongTermReferencePictureSequenceParameterSet, (byte)longTermPictures);
    }

    /// <summary>Writes the sizes of the tile columns or rows from their boundaries, each minus 1; the last one is left out because it follows from the others.</summary>
    /// <param name="block">The picture parameter buffer.</param>
    /// <param name="offset">Where the array is.</param>
    /// <param name="capacity">How many entries the array holds.</param>
    /// <param name="boundaries">The boundaries, one more than there are tiles.</param>
    internal static void WriteSizes(VaBlock block, int offset, int capacity, int[] boundaries)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(boundaries);
        for (var capacityIndex = 0; capacityIndex < boundaries.Length - ImpliedTiles && capacityIndex < capacity; capacityIndex++)
        {
            block.Set(offset + (capacityIndex * sizeof(ushort)), (ushort)(boundaries[capacityIndex + 1] - boundaries[capacityIndex] - 1));
        }
    }

    /// <summary>Writes tile columns and rows in coding tree blocks, reusing the last picture's layout.</summary>
    /// <param name="block">The picture parameter buffer.</param>
    /// <param name="sequence">The sequence parameter set.</param>
    /// <param name="picture">The picture parameter set.</param>
    /// <param name="cache">The decoder's most recent tile layout.</param>
    internal static void WriteTiles(VaBlock block, H265SequenceParameterSet sequence, H265PictureParameterSet picture, ref VaH265TileLayoutCache cache)
    {
        if (!picture.Tiles.Enabled)
        {
            return;
        }

        var layout = cache.Layout;
        if (layout is null || !ReferenceEquals(cache.PictureParameters, picture))
        {
            layout = new(sequence, picture);
            cache = new(picture, layout);
        }

        block.Set(VaH265Layout.TileColumnsMinus1, (byte)(picture.Tiles.Columns - 1));
        block.Set(VaH265Layout.TileRowsMinus1, (byte)(picture.Tiles.Rows - 1));
        WriteSizes(block, VaH265Layout.ColumnWidthMinus1, VaH265Layout.ColumnWidthCount, layout.ColumnBoundaries);
        WriteSizes(block, VaH265Layout.RowHeightMinus1, VaH265Layout.RowHeightCount, layout.RowBoundaries);
    }

    /// <summary>Writes the settings of a slice that are plain numbers.</summary>
    /// <param name="block">The slice parameter buffer.</param>
    /// <param name="header">The slice segment header.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    internal static void WriteSliceSettings(VaBlock block, H265SliceHeader header, H265PictureParameterSet pictureParameterSet)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(pictureParameterSet);
        var references = header.References;
        var temporal = header.TemporalMotionVectorPredictor && header.SliceType != H265SliceType.I;
        block.Set(VaH265Layout.CollocatedReferenceIndex, temporal ? (byte)references.CollocatedReferenceIndex : NoReference);
        block.Set(VaH265Layout.NumberReferenceIndexList0ActiveMinus1, (byte)Math.Max(references.NumberReferenceIndexL0 - 1, 0));
        block.Set(VaH265Layout.NumberReferenceIndexList1ActiveMinus1, (byte)Math.Max(references.NumberReferenceIndexL1 - 1, 0));
        block.Set(VaH265Layout.SliceQuantiserDelta, (sbyte)(header.Quantization.SliceQuantiser - pictureParameterSet.Quantization.InitialQuantiser));
        block.Set(VaH265Layout.SliceChromaBlueQuantiserOffset, (sbyte)header.Quantization.ChromaBlueQuantiserOffset);
        block.Set(VaH265Layout.SliceChromaRedQuantiserOffset, (sbyte)header.Quantization.ChromaRedQuantiserOffset);
        block.Set(VaH265Layout.SliceBetaOffsetDividedBy2, (sbyte)header.Deblocking.BetaOffsetDividedBy2);
        block.Set(VaH265Layout.SliceClipThresholdOffsetDividedBy2, (sbyte)header.Deblocking.ClippingThresholdOffsetDividedBy2);
        block.Set(VaH265Layout.FiveMinusMaximumNumberMergeCandidate, (byte)(MergeCandidateBase - references.MaximumMergeCandidate));
    }

    /// <summary>Packs the long slice flags.</summary>
    /// <param name="header">The slice segment header.</param>
    /// <param name="last">Whether this is the last slice segment of the picture.</param>
    /// <returns>The word.</returns>
    internal static uint SliceFlags(H265SliceHeader header, bool last)
    {
        ArgumentNullException.ThrowIfNull(header);
        return Bit(last)
            | (Bit(header.Segment.Dependent) << 1)
            | ((uint)header.SliceType << 2)
            | (Bit(header.SampleAdaptiveOffsetLuma) << 6)
            | (Bit(header.SampleAdaptiveOffsetChroma) << 7)
            | (Bit(header.References.MotionVectorDifferenceL1Zero) << 8)
            | (Bit(header.References.CabacInitialization) << 9)
            | (Bit(header.TemporalMotionVectorPredictor) << 10)
            | (Bit(header.Deblocking.Disabled) << 11)
            | (Bit(header.References.CollocatedFromL0) << 12)
            | (Bit(header.Deblocking.LoopFilterAcrossSlices) << 13);
    }

    /// <summary>Writes the explicit prediction weights of a slice as the differences from the default weight.</summary>
    /// <param name="block">The slice parameter buffer.</param>
    /// <param name="weights">The weights the slice sent.</param>
    internal static void WriteWeights(VaBlock block, H265PredictionWeights weights)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(weights);
        block.Set(VaH265Layout.LumaLogarithm2WeightDenominator, (byte)weights.LumaLog2Denominator);
        block.Set(VaH265Layout.DeltaChromaLogarithm2WeightDenominator, (sbyte)(weights.ChromaLog2Denominator - weights.LumaLog2Denominator));
        WriteWeightList(block, weights, weights.List0, VaH265Layout.DeltaLumaWeightList0, VaH265Layout.DeltaChromaWeightList0);
        if (weights.List1 is { } list1)
        {
            WriteWeightList(block, weights, list1, VaH265Layout.DeltaLumaWeightList1, VaH265Layout.DeltaChromaWeightList1);
        }
    }

    /// <summary>Finds whether a stream uses a coding tool of the range extensions, which the hardware path does not take.</summary>
    /// <param name="range">The range extension tools.</param>
    /// <returns><see langword="true"/> when any such tool is on.</returns>
    private static bool UsesRangeTools(H265RangeTools range) =>
        range.TransformSkipRotation
        || range.TransformSkipContext
        || range.ImplicitResidualDifferentialPulseCodeModulation
        || range.ExplicitResidualDifferentialPulseCodeModulation
        || range.PersistentRice
        || range.ExtendedPrecision
        || range.CabacBypassAlignment;

    /// <summary>Writes the weights of one reference list.</summary>
    /// <param name="block">The slice parameter buffer.</param>
    /// <param name="weights">The slice's weights, which hold the denominators.</param>
    /// <param name="list">The weights of the list.</param>
    /// <param name="lumaWeight">Where the luma weight differences go; the luma offsets follow them.</param>
    /// <param name="chromaWeight">Where the chroma weight differences go; the chroma offsets follow them.</param>
    private static void WriteWeightList(VaBlock block, H265PredictionWeights weights, H265WeightList list, int lumaWeight, int chromaWeight)
    {
        var lumaOffset = lumaWeight + VaH265Layout.ReferenceListCount;
        var chromaOffset = chromaWeight + (VaH265Layout.ReferenceListCount * ChromaComponents);
        var count = Math.Min(list.Count, VaH265Layout.ReferenceListCount);
        for (var index = 0; index < count; index++)
        {
            block.Set(lumaWeight + index, (sbyte)(list.LumaWeight[index] - (1 << weights.LumaLog2Denominator)));
            block.Set(lumaOffset + index, (sbyte)list.LumaOffset[index]);
            for (var chromaComponentIndex = 0; chromaComponentIndex < ChromaComponents; chromaComponentIndex++)
            {
                var entry = (index * ChromaComponents) + chromaComponentIndex;
                block.Set(chromaWeight + entry, (sbyte)(list.ChromaWeight[entry] - (1 << weights.ChromaLog2Denominator)));
                block.Set(chromaOffset + entry, (sbyte)list.ChromaOffset[entry]);
            }
        }
    }
}
