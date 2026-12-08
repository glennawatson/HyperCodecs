// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Reads the syntax elements of the macroblock layer, either with CAVLC or with CABAC.</summary>
internal abstract class H264FullEntropy
{
    /// <summary>Gets a value indicating whether the elements are CABAC coded.</summary>
    internal abstract bool IsContextAdaptiveBinaryArithmeticCoding { get; }

    /// <summary>Gets a value indicating whether the slice data has run out.</summary>
    internal abstract bool IsOverrun { get; }

    /// <summary>Reads mb_type.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The macroblock type, numbered as the table of the slice type numbers it: SI slices count the SI type as 0 and the I types from 1.</returns>
    internal abstract int ReadMacroblockType(H264FullSlice slice);

    /// <summary>Reads sub_mb_type.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The sub-macroblock type.</returns>
    internal abstract int ReadSubMacroblockType(H264FullSlice slice);

    /// <summary>Reads transform_size_8x8_flag.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The flag.</returns>
    internal abstract bool ReadTransform8x8Flag(H264FullSlice slice);

    /// <summary>Reads prev_intra4x4_pred_mode_flag and, when it is not set, rem_intra4x4_pred_mode.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>-1 when the mode is the predicted one, otherwise the remaining mode.</returns>
    internal abstract int ReadIntraMode(H264FullSlice slice);

    /// <summary>Reads intra_chroma_pred_mode.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The mode.</returns>
    internal abstract int ReadIntraChromaMode(H264FullSlice slice);

    /// <summary>Reads ref_idx_l0 or ref_idx_l1.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">0 or 1.</param>
    /// <param name="x">The column of the partition's first 4x4 block.</param>
    /// <param name="y">The row of the partition's first 4x4 block.</param>
    /// <param name="maximum">The largest index the list allows.</param>
    /// <returns>The reference index.</returns>
    internal abstract int ReadReferenceIndex(H264FullSlice slice, int list, int x, int y, int maximum);

    /// <summary>Reads one component of mvd_l0 or mvd_l1.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">0 or 1.</param>
    /// <param name="x">The column of the partition's first 4x4 block.</param>
    /// <param name="y">The row of the partition's first 4x4 block.</param>
    /// <param name="component">0 for horizontal, 1 for vertical.</param>
    /// <returns>The motion vector difference.</returns>
    internal abstract int ReadMotionVectorDifference(H264FullSlice slice, int list, int x, int y, int component);

    /// <summary>Reads coded_block_pattern.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="isIntra">Whether the macroblock is intra coded.</param>
    /// <returns>The pattern: the luma bits, then the chroma value times 16.</returns>
    internal abstract int ReadCodedBlockPattern(H264FullSlice slice, bool isIntra);

    /// <summary>Reads mb_qp_delta.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The change of the quantiser.</returns>
    internal abstract int ReadQuantiserDelta(H264FullSlice slice);

    /// <summary>Reads one block of transform coefficient levels.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="category">The block category: 0 Intra16x16 average levels, 1 Intra16x16 detail levels, 2 4x4, 3 chroma average levels,
    /// 4 chroma detail levels, 5 8x8, and 6 to 13 the same for the two chroma planes of 4:4:4 video.</param>
    /// <param name="plane">The colour plane the block belongs to.</param>
    /// <param name="x">The column of the block's first sample within the macroblock's plane.</param>
    /// <param name="y">The row of the block's first sample within the macroblock's plane.</param>
    /// <param name="levels">Receives the levels in scan order; it holds as many values as the block has.</param>
    /// <returns>The number of non-zero levels.</returns>
    internal abstract int ReadResidualBlock(H264FullSlice slice, int category, int plane, int x, int y, Span<int> levels);

    /// <summary>Reads the samples of an I_PCM macroblock.</summary>
    /// <param name="slice">The slice.</param>
    internal abstract void ReadPulseCodeModulationSamples(H264FullSlice slice);
}
