// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Counts the symbols used by a scan for image-specific Huffman tables.</summary>
/// <param name="frequencies">The zeroed counters for each average and detail table.</param>
internal ref struct JpegHuffmanFrequencySink(Span<uint> frequencies) : IJpegHuffmanSink, IJpegEncoderBlockSink
{
    /// <summary>The histogram for each table in the scan.</summary>
    private readonly Span<uint> _frequencies = frequencies;

    /// <summary>The detail counters selected for this block.</summary>
    private Span<uint> _remainingCoefficientFrequencies;

    /// <inheritdoc/>
    static bool IJpegHuffmanSink.ConsumesRawBits => false;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    readonly void IJpegHuffmanSink.WriteAverage(int pair, int category, int value) =>
        _frequencies[(pair * JpegEncoderTables.Alphabet) + category]++;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpegHuffmanSink.SelectDetail(int pair) =>
        _remainingCoefficientFrequencies = _frequencies.Slice((pair + JpegEncoderTables.TablePairs) * JpegEncoderTables.Alphabet, JpegEncoderTables.Alphabet);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    readonly void IJpegHuffmanSink.WriteDetail(int symbol, int value, int category) => _remainingCoefficientFrequencies[symbol]++;

    /// <inheritdoc/>
    readonly void IJpegHuffmanSink.WriteBits(uint bits, int length)
    {
        // Correction bits are not Huffman symbols.
    }

    /// <inheritdoc/>
    readonly void IJpegRestartSink.Restart(int index)
    {
        // The scan traversal resets predictors. RST itself has no Huffman symbol.
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpegEncoderBlockSink.WriteBlock(scoped ReadOnlySpan<int> coefficients, int pair, scoped ref int predictor) =>
        JpegEncoderBlock.Write(ref this, coefficients, pair, ref predictor);
}
