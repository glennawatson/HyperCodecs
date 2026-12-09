// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The active quantisation and entropy tables available when a scan starts.</summary>
/// <param name="huffman">The defined Huffman tables.</param>
/// <param name="quantisation">The defined inverse quantisation tables.</param>
/// <param name="conditioning">The arithmetic conditioning parameters by destination.</param>
internal readonly ref struct JpegDiscreteCosineTransformScanTables(in JpegHuffmanTables huffman, ReadOnlySpan<ushort> quantisation, ReadOnlySpan<JpegArithmeticCondition> conditioning)
{
    /// <summary>Gets the active Huffman tables.</summary>
    internal JpegHuffmanTables Huffman { get; } = huffman;

    /// <summary>Gets the active quantisation tables.</summary>
    internal ReadOnlySpan<ushort> Quantisation { get; } = quantisation;

    /// <summary>Gets the current arithmetic conditioning parameters.</summary>
    internal ReadOnlySpan<JpegArithmeticCondition> Conditioning { get; } = conditioning;
}
