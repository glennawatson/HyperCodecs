// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>The per-picture fields of a VP6 frame header.</summary>
/// <param name="IsKey">Whether the picture is intra coded.</param>
/// <param name="Columns">The width in macroblocks, or zero for an inter picture.</param>
/// <param name="Rows">The height in macroblocks, or zero for an inter picture.</param>
/// <param name="RefreshesGolden">Whether the decoded picture becomes the golden picture.</param>
/// <param name="UsesHuffmanModels">Whether the coefficient probabilities are turned into Huffman codes.</param>
/// <param name="SecondPartitionStart">The offset of the coefficient partition, or -1 when coefficients follow the modes.</param>
internal readonly record struct Vp6FrameHeader(bool IsKey, int Columns, int Rows, bool RefreshesGolden, bool UsesHuffmanModels, int SecondPartitionStart)
{
    /// <summary>Gets a value indicating whether the coefficients are Huffman coded in their own partition.</summary>
    internal bool HasHuffmanPartition => SecondPartitionStart >= 0 && UsesHuffmanModels;

    /// <summary>Gets a value indicating whether the coefficients are range coded in their own partition.</summary>
    internal bool HasRangePartition => SecondPartitionStart >= 0 && !UsesHuffmanModels;
}
