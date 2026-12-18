// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Writes the syntax preceding the samples of a High 10 I_PCM picture.</summary>
internal static class H264PulseCodeModulationHeaders
{
    /// <summary>The permitted I_PCM sample range is the full byte range in the High 10 profile (H.264 §7.4.5).</summary>
    private const uint High10 = 110;

    /// <summary>The H.264 level_idc for Level 1, which has no SliceRate limit.</summary>
    private const uint SmallLevel = 10;

    /// <summary>The H.264 level_idc for Level 5.1, used for larger pictures.</summary>
    private const uint LargeLevel = 51;

    /// <summary>The Level 5.1 SliceRate in H.264 Table A-4.</summary>
    private const int LargeSliceRate = 24;

    /// <summary>The frame number width when log2_max_frame_num_minus4 is zero.</summary>
    private const int FrameNumberBits = 4;

    /// <summary>The picture order mode without per-slice order fields.</summary>
    private const int DirectPictureOrder = 2;

    /// <summary>The width of weighted_bipred_idc.</summary>
    private const int WeightedBidirectionalPredictionBits = 2;

    /// <summary>The I slice code in H.264 Table 7-6.</summary>
    private const int Intra = 2;

    /// <summary>Writes the sequence parameter set of H.264 §7.3.2.1.</summary>
    /// <param name="bits">The Annex B writer.</param>
    /// <param name="size">The validated picture dimensions.</param>
    internal static void WriteSequence(scoped ref H264AnnexBWriter bits, H264PulseCodeModulationGeometry size)
    {
        bits.StartNetworkAbstractionLayer(H264NetworkAbstractionLayer.SequenceParameterSet);
        bits.WriteBits(High10, H264Layout.SampleBits);
        bits.WriteBits(0, H264Layout.SampleBits); // No constraint flags; reserved bits are zero.

        // Level 1 accommodates these pictures and permits a slice with fewer than 24 macroblocks at initial removal.
        var level = size.Rows * size.Columns < LargeSliceRate ? SmallLevel : LargeLevel;
        bits.WriteBits(level, H264Layout.SampleBits);
        bits.WriteUnsigned(0); // seq_parameter_set_id
        WriteColourAndOrder(ref bits);
        bits.WriteUnsigned(size.Columns - 1);
        bits.WriteUnsigned(size.Rows - 1);
        bits.WriteFlag(true); // frame_mbs_only_flag
        bits.WriteFlag(true); // direct_8x8_inference_flag
        WriteCrop(ref bits, size);
        bits.WriteFlag(false); // vui_parameters_present_flag
        bits.FinishRawByteSequencePayload();
    }

    /// <summary>Writes the picture parameter set of H.264 §7.3.2.2.</summary>
    /// <param name="bits">The Annex B writer.</param>
    internal static void WritePicture(scoped ref H264AnnexBWriter bits)
    {
        bits.StartNetworkAbstractionLayer(H264NetworkAbstractionLayer.PictureParameterSet);
        bits.WriteUnsigned(0); // pic_parameter_set_id
        bits.WriteUnsigned(0); // seq_parameter_set_id
        bits.WriteFlag(false); // entropy_coding_mode_flag (CAVLC)
        bits.WriteFlag(false); // bottom_field_pic_order_in_frame_present_flag
        bits.WriteUnsigned(0); // num_slice_groups_minus1
        bits.WriteUnsigned(0); // num_ref_idx_l0_active_minus1
        bits.WriteUnsigned(0); // num_ref_idx_l1_active_minus1
        bits.WriteFlag(false); // weighted_pred_flag
        bits.WriteBits(0, WeightedBidirectionalPredictionBits);
        bits.WriteUnsigned(0); // pic_init_qp_minus26; se(v) and ue(v) code zero identically.
        bits.WriteUnsigned(0); // pic_init_qs_minus26
        bits.WriteUnsigned(0); // chroma_qp_index_offset
        bits.WriteFlag(true); // deblocking_filter_control_present_flag
        bits.WriteFlag(false); // constrained_intra_pred_flag
        bits.WriteFlag(false); // redundant_pic_cnt_present_flag
        bits.FinishRawByteSequencePayload();
    }

    /// <summary>Writes the IDR slice header of H.264 §7.3.3.</summary>
    /// <param name="bits">The Annex B writer.</param>
    /// <param name="firstMacroblock">The raster index of the first macroblock in this slice.</param>
    internal static void WriteSlice(scoped ref H264AnnexBWriter bits, int firstMacroblock)
    {
        bits.StartNetworkAbstractionLayer(H264NetworkAbstractionLayer.InstantaneousDecodingRefreshSlice);
        bits.WriteUnsigned(firstMacroblock);
        bits.WriteUnsigned(Intra);
        bits.WriteUnsigned(0); // pic_parameter_set_id
        bits.WriteBits(0, FrameNumberBits);
        bits.WriteUnsigned(0); // idr_pic_id
        bits.WriteFlag(false); // no_output_of_prior_pics_flag
        bits.WriteFlag(false); // long_term_reference_flag
        bits.WriteUnsigned(0); // slice_qp_delta
        bits.WriteUnsigned(1); // disable_deblocking_filter_idc; preserve every I_PCM sample.
    }

    /// <summary>Writes the 8-bit 4:2:0 coding and picture order fields.</summary>
    /// <param name="bits">The Annex B writer.</param>
    private static void WriteColourAndOrder(scoped ref H264AnnexBWriter bits)
    {
        bits.WriteUnsigned(1); // chroma_format_idc (4:2:0)
        bits.WriteUnsigned(0); // bit_depth_luma_minus8
        bits.WriteUnsigned(0); // bit_depth_chroma_minus8
        bits.WriteFlag(false); // qpprime_y_zero_transform_bypass_flag
        bits.WriteFlag(false); // seq_scaling_matrix_present_flag
        bits.WriteUnsigned(0); // log2_max_frame_num_minus4
        bits.WriteUnsigned(DirectPictureOrder);
        bits.WriteUnsigned(1); // num_ref_frames
        bits.WriteFlag(false); // gaps_in_frame_num_value_allowed_flag
    }

    /// <summary>Signals the visible picture dimensions when the coded picture is padded.</summary>
    /// <param name="bits">The Annex B writer.</param>
    /// <param name="size">The validated picture dimensions.</param>
    private static void WriteCrop(scoped ref H264AnnexBWriter bits, H264PulseCodeModulationGeometry size)
    {
        var hasCrop = size.RightCrop != 0 || size.BottomCrop != 0;
        bits.WriteFlag(hasCrop);
        if (!hasCrop)
        {
            return;
        }

        bits.WriteUnsigned(0); // frame_crop_left_offset
        bits.WriteUnsigned(size.RightCrop);
        bits.WriteUnsigned(0); // frame_crop_top_offset
        bits.WriteUnsigned(size.BottomCrop);
    }
}
