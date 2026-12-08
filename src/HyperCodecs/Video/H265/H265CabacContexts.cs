// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Names where the context variables of each syntax element start in the context array, and sets them up for a slice (9.3.2.2).</summary>
internal static class H265CabacContexts
{
    /// <summary>The context of sao_merge_left_flag and sao_merge_up_flag.</summary>
    internal const int SampleAdaptiveOffsetMerge = 0;

    /// <summary>The context of the first bin of sao_type_idx_luma and sao_type_idx_chroma.</summary>
    internal const int SampleAdaptiveOffsetType = 1;

    /// <summary>The three contexts of split_cu_flag.</summary>
    internal const int SplitCodingUnit = 2;

    /// <summary>The context of cu_transquant_bypass_flag.</summary>
    internal const int TransformQuantizationBypass = 5;

    /// <summary>The three contexts of cu_skip_flag.</summary>
    internal const int CodingUnitSkip = 6;

    /// <summary>The context of pred_mode_flag.</summary>
    internal const int IntraInterPredictionMode = 9;

    /// <summary>The four contexts of part_mode.</summary>
    internal const int PartMode = 10;

    /// <summary>The context of prev_intra_luma_pred_flag.</summary>
    internal const int PreviousIntraLumaPrediction = 14;

    /// <summary>The context of intra_chroma_pred_mode.</summary>
    internal const int IntraChromaPredictionMode = 15;

    /// <summary>The context of rqt_root_cbf.</summary>
    internal const int ResidualQuadtreeRootCodedBlockFlag = 16;

    /// <summary>The context of merge_flag.</summary>
    internal const int MergeFlag = 17;

    /// <summary>The context of merge_idx.</summary>
    internal const int MergeIndex = 18;

    /// <summary>The five contexts of inter_pred_idc.</summary>
    internal const int InterPredictionIndicator = 19;

    /// <summary>The two contexts of ref_idx_l0 and ref_idx_l1.</summary>
    internal const int ReferenceIndex = 24;

    /// <summary>The context of mvp_l0_flag and mvp_l1_flag.</summary>
    internal const int MotionVectorPredictorFlag = 26;

    /// <summary>The three contexts of split_transform_flag.</summary>
    internal const int SplitTransform = 27;

    /// <summary>The two contexts of cbf_luma.</summary>
    internal const int CodedBlockFlagLuma = 30;

    /// <summary>The five contexts of cbf_cb and cbf_cr.</summary>
    internal const int CodedBlockFlagChroma = 32;

    /// <summary>The context of abs_mvd_greater0_flag.</summary>
    internal const int AbsoluteMotionVectorDifferenceGreater0 = 37;

    /// <summary>The context of abs_mvd_greater1_flag.</summary>
    internal const int AbsoluteMotionVectorDifferenceGreater1 = 38;

    /// <summary>The two contexts of cu_qp_delta_abs.</summary>
    internal const int CodingUnitQuantiserDeltaAbsolute = 39;

    /// <summary>The two contexts of transform_skip_flag: luma, then chroma.</summary>
    internal const int TransformSkip = 41;

    /// <summary>The eighteen contexts of last_sig_coeff_x_prefix.</summary>
    internal const int LastSignificantCoefficientX = 43;

    /// <summary>The eighteen contexts of last_sig_coeff_y_prefix.</summary>
    internal const int LastSignificantCoefficientY = 61;

    /// <summary>The four contexts of coded_sub_block_flag.</summary>
    internal const int CodedSubBlock = 79;

    /// <summary>The 44 contexts of sig_coeff_flag: 27 for luma, 15 for chroma, then one for skipped luma and one for skipped chroma.</summary>
    internal const int SignificantCoefficient = 83;

    /// <summary>The 24 contexts of coeff_abs_level_greater1_flag.</summary>
    internal const int Greater1 = 127;

    /// <summary>The six contexts of coeff_abs_level_greater2_flag.</summary>
    internal const int Greater2 = 151;

    /// <summary>The two contexts of explicit_rdpcm_flag.</summary>
    internal const int ExplicitResidualDifferentialPulseCodeModulation = 157;

    /// <summary>The two contexts of explicit_rdpcm_dir_flag.</summary>
    internal const int ExplicitResidualDifferentialPulseCodeModulationDirection = 159;

    /// <summary>The context of cu_chroma_qp_offset_flag.</summary>
    internal const int CodingUnitChromaQuantiserOffsetFlag = 161;

    /// <summary>The context of cu_chroma_qp_offset_idx.</summary>
    internal const int CodingUnitChromaQuantiserOffsetIndex = 162;

    /// <summary>The eight contexts of log2_res_scale_abs_plus1.</summary>
    internal const int Log2ResidualScale = 163;

    /// <summary>The two contexts of res_scale_sign_flag.</summary>
    internal const int ResidualScaleSign = 171;

    /// <summary>The number of context variables.</summary>
    internal const int Count = 173;

    /// <summary>The largest quantiser the initialisation uses.</summary>
    private const int MaximumInitialQuantiser = 51;

    /// <summary>The shift that finds the slope from an initValue.</summary>
    private const int SlopeShift = 4;

    /// <summary>The mask that finds the offset from an initValue.</summary>
    private const int OffsetMask = 15;

    /// <summary>The slope's step.</summary>
    private const int SlopeStep = 5;

    /// <summary>The slope's base.</summary>
    private const int SlopeBase = 45;

    /// <summary>The shift of the offset index.</summary>
    private const int OffsetShift = 3;

    /// <summary>The offset's base.</summary>
    private const int OffsetBase = 16;

    /// <summary>The shift that scales the slope by the quantiser.</summary>
    private const int QuantiserShift = 4;

    /// <summary>The smallest state the clip allows.</summary>
    private const int MinimumState = 1;

    /// <summary>The largest state the clip allows.</summary>
    private const int MaximumState = 126;

    /// <summary>The largest state that has the more probable symbol 0.</summary>
    private const int MaximumZeroState = 63;

    /// <summary>The initialisation type of P slices, or of B slices with cabac_init_flag set.</summary>
    private const int TypeFirst = 1;

    /// <summary>The initialisation type of B slices, or of P slices with cabac_init_flag set.</summary>
    private const int TypeSecond = 2;

    /// <summary>The shift of the probability state in a stored context.</summary>
    private const int StateShift = 1;

    /// <summary>Picks the initialisation type of a slice (9-7).</summary>
    /// <param name="sliceType">0 for B, 1 for P, 2 for I.</param>
    /// <param name="cabacInitialization">The cabac_init_flag.</param>
    /// <returns>0, 1 or 2.</returns>
    internal static int InitializationTypeOf(int sliceType, bool cabacInitialization)
    {
        if (sliceType == H265SliceType.I)
        {
            return 0;
        }

        var swap = sliceType == H265SliceType.P ? cabacInitialization : !cabacInitialization;
        return swap ? TypeSecond : TypeFirst;
    }

    /// <summary>Sets every context variable to its starting state for a slice (9-5 and 9-6).</summary>
    /// <param name="states">Receives the states, one byte each: the probability state in the high bits and the more probable symbol in the low bit.</param>
    /// <param name="initializationType">The initialisation type from <see cref="InitializationTypeOf"/>.</param>
    /// <param name="sliceQuantizer">The quantiser the slice starts from.</param>
    internal static void Initialize(Span<byte> states, int initializationType, int sliceQuantizer)
    {
        var values = initializationType switch
        {
            0 => H265CabacInitializationValues.Intra,
            TypeFirst => H265CabacInitializationValues.First,
            _ => H265CabacInitializationValues.Second,
        };
        var quantizer = Math.Clamp(sliceQuantizer, 0, MaximumInitialQuantiser);
        for (var index = 0; index < Count; index++)
        {
            var slope = ((values[index] >> SlopeShift) * SlopeStep) - SlopeBase;
            var offset = ((values[index] & OffsetMask) << OffsetShift) - OffsetBase;
            var preliminaryState = Math.Clamp(((slope * quantizer) >> QuantiserShift) + offset, MinimumState, MaximumState);
            var mostProbableSymbol = preliminaryState > MaximumZeroState ? 1 : 0;
            var state = mostProbableSymbol == 1 ? preliminaryState - MaximumZeroState - 1 : MaximumZeroState - preliminaryState;
            states[index] = (byte)((state << StateShift) | mostProbableSymbol);
        }
    }
}
