// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Writes HEVC clause 7.3.2 parameter sets for single-layer, eight-bit PCM pictures.</summary>
internal static class H265PcmParameterSets
{
    /// <summary>The width of video parameter set IDs.</summary>
    private const int VideoParameterSetIdentifierBits = 4;

    /// <summary>The width of the temporal sublayer count minus one.</summary>
    private const int SubLayerBits = 3;

    /// <summary>The width of the maximum layer ID.</summary>
    private const int LayerBits = 6;

    /// <summary>The width of the fixed reserved value in the VPS.</summary>
    private const int VideoParameterSetReservedBits = 16;

    /// <summary>The paired base-layer flags and the paired absent VPS tail flags.</summary>
    private const int FlagPairBits = 2;

    /// <summary>The HEVC identifier for 4:2:0 chroma.</summary>
    private const int Chroma420 = 1;

    /// <summary>The minimum CU and minimum PCM sizes, coded as their logarithm minus three.</summary>
    private const int BlockSizeMinus3 = H265PcmLayout.BlockLog2 - 3;

    /// <summary>The width of the PCM component depth field.</summary>
    private const int PcmDepthBits = 4;

    /// <summary>The eight-bit PCM component depth, coded minus one.</summary>
    private const int PcmDepthMinus1 = 7;

    /// <summary>The maximum transform block logarithm minus the minimum transform block logarithm.</summary>
    private const int TransformLog2Difference = 3;

    /// <summary>Writes and terminates the video parameter set of clause 7.3.2.1.</summary>
    /// <param name="bits">The raw VPS header writer.</param>
    internal static void Video(ref H265PcmHeaderBits bits)
    {
        bits.Fixed(0, VideoParameterSetIdentifierBits);
        bits.Fixed(0b11, FlagPairBits);
        bits.Fixed(0, LayerBits + SubLayerBits);
        bits.Fixed(1, 1); // temporal_id_nesting_flag
        bits.Fixed(ushort.MaxValue, VideoParameterSetReservedBits);
        ProfileTierLevel(ref bits);
        Ordering(ref bits);
        bits.Fixed(0, LayerBits); // vps_max_layer_id
        bits.Unsigned(0); // vps_num_layer_sets_minus1
        bits.Fixed(0, FlagPairBits); // timing, extension
        bits.StopAndAlign();
    }

    /// <summary>Writes and terminates the sequence parameter set of clause 7.3.2.2.</summary>
    /// <param name="bits">The raw SPS header writer.</param>
    /// <param name="layout">The coded dimensions and output cropping.</param>
    internal static void Sequence(ref H265PcmHeaderBits bits, H265PcmLayout layout)
    {
        bits.Fixed(0, VideoParameterSetIdentifierBits + SubLayerBits);
        bits.Fixed(1, 1); // temporal_id_nesting_flag
        ProfileTierLevel(ref bits);
        bits.Unsigned(0); // sps_seq_parameter_set_id
        bits.Unsigned(Chroma420);
        bits.Unsigned(layout.CodedWidth);
        bits.Unsigned(layout.CodedHeight);
        ConformanceWindow(ref bits, layout);
        bits.Unsigned(0); // bit_depth_luma_minus8
        bits.Unsigned(0); // bit_depth_chroma_minus8
        bits.Unsigned(0); // log2_max_pic_order_cnt_lsb_minus4
        Ordering(ref bits);
        BlockSizes(ref bits);
        bits.Unsigned(0); // num_short_term_ref_pic_sets
        const int AbsentTailFlags = 5;
        bits.Fixed(0, AbsentTailFlags); // long-term references, temporal MVP, smoothing, VUI, extension
        bits.StopAndAlign();
    }

    /// <summary>Writes and terminates the picture parameter set of clause 7.3.2.3.</summary>
    /// <param name="bits">The raw PPS header writer.</param>
    internal static void Picture(ref H265PcmHeaderBits bits)
    {
        const int InitialFlags = 7;
        const int TransformFlags = 3;
        const int PredictionAndSegmentationFlags = 7;
        const int DeblockingControl = 0b101;
        const int DeblockingFlags = 3;
        const int ScalingAndListsFlags = 2;
        const int ExtensionFlags = 2;
        bits.Unsigned(0); // pps_pic_parameter_set_id
        bits.Unsigned(0); // pps_seq_parameter_set_id
        bits.Fixed(0, InitialFlags); // no dependent slices, output flag, extra bits, sign hiding, or CABAC override
        bits.Unsigned(0); // num_ref_idx_l0_default_active_minus1
        bits.Unsigned(0); // num_ref_idx_l1_default_active_minus1
        bits.Unsigned(0); // init_qp_minus26
        bits.Fixed(0, TransformFlags); // constrained intra, transform skip and QP changes
        bits.Unsigned(0); // pps_cb_qp_offset
        bits.Unsigned(0); // pps_cr_qp_offset
        bits.Fixed(0, PredictionAndSegmentationFlags); // no slice chroma offsets, weighting, bypass, tiles, wavefront, or cross-slice filtering
        bits.Fixed(DeblockingControl, DeblockingFlags); // PPS disables deblocking without slice overrides
        bits.Fixed(0, ScalingAndListsFlags);
        bits.Unsigned(0); // log2_parallel_merge_level_minus2
        bits.Fixed(0, ExtensionFlags);
        bits.StopAndAlign();
    }

    /// <summary>Writes profile_tier_level() for one temporal sublayer (clause 7.3.3).</summary>
    /// <param name="bits">The raw parameter-set header writer.</param>
    private static void ProfileTierLevel(ref H265PcmHeaderBits bits)
    {
        const int MainHighTier = 0b00100001;
        const int ByteBits = 8;
        const uint MainCompatible = 0x40000000;
        const int ProgressiveFrame = 0b1011;
        const int SourceFlags = 4;
        const int WordBits = sizeof(uint) * ByteBits;
        const int RemainingConstraintBits = 44 - WordBits;
        const int Level41 = 123;
        bits.Fixed(MainHighTier, ByteBits);
        bits.Fixed(MainCompatible, WordBits);
        bits.Fixed(ProgressiveFrame, SourceFlags);
        bits.Fixed(0, WordBits);
        bits.Fixed(0, RemainingConstraintBits);
        bits.Fixed(Level41, ByteBits);
    }

    /// <summary>Writes the minimal decoded picture buffer and forbids reordering.</summary>
    /// <param name="bits">The raw parameter-set header writer.</param>
    private static void Ordering(ref H265PcmHeaderBits bits)
    {
        bits.Fixed(0, 1);
        bits.Unsigned(0);
        bits.Unsigned(0);
        bits.Unsigned(0);
    }

    /// <summary>Writes equal minimum and maximum luma block sizes, so no CU split flags occur.</summary>
    /// <param name="bits">The raw parameter-set header writer.</param>
    private static void BlockSizes(ref H265PcmHeaderBits bits)
    {
        const int ScalingAsymmetricMotionPartitionSampleAdaptiveOffsetAndPcm = 0b0001;
        const int CodingFlags = 4;
        bits.Unsigned(BlockSizeMinus3);
        bits.Unsigned(0); // log2_diff_max_min_luma_coding_block_size
        bits.Unsigned(0); // log2_min_transform_block_size_minus2
        bits.Unsigned(TransformLog2Difference);
        bits.Unsigned(0); // max_transform_hierarchy_depth_inter
        bits.Unsigned(0); // max_transform_hierarchy_depth_intra
        bits.Fixed(ScalingAsymmetricMotionPartitionSampleAdaptiveOffsetAndPcm, CodingFlags);
        bits.Fixed(PcmDepthMinus1, PcmDepthBits);
        bits.Fixed(PcmDepthMinus1, PcmDepthBits);
        bits.Unsigned(BlockSizeMinus3);
        bits.Unsigned(0); // log2_diff_max_min_pcm_luma_coding_block_size
        bits.Fixed(1, 1); // pcm_loop_filter_disabled_flag
    }

    /// <summary>Writes the clause 7.4.3.2 output cropping in 4:2:0 chroma sample units.</summary>
    /// <param name="bits">The raw sequence parameter-set header writer.</param>
    /// <param name="layout">The padded picture layout.</param>
    private static void ConformanceWindow(ref H265PcmHeaderBits bits, H265PcmLayout layout)
    {
        var cropped = (layout.CropRight | layout.CropBottom) != 0;
        bits.Fixed(cropped ? 1U : 0U, 1);
        if (!cropped)
        {
            return;
        }

        bits.Unsigned(0);
        bits.Unsigned(layout.CropRight);
        bits.Unsigned(0);
        bits.Unsigned(layout.CropBottom);
    }
}
