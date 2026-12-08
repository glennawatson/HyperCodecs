// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Writes each scan symbol using the active canonical codes.</summary>
/// <typeparam name="TWriter">The destination of the packed bytes.</typeparam>
/// <param name="writer">The packed entropy output with its scratch reservation.</param>
/// <param name="codes">The bank of average tables followed by detail tables.</param>
internal ref struct JpegHuffmanBitSink<TWriter>(JpegEntropyWriter<TWriter> writer, ReadOnlySpan<uint> codes) : IJpegHuffmanSink, IJpegEncoderBlockSink
    where TWriter : IBufferWriter<byte>, allows ref struct
{
    /// <summary>The canonical codes for the full scan.</summary>
    private readonly ReadOnlySpan<uint> _codes = codes;

    /// <summary>The current bit register and output buffers.</summary>
    private JpegEntropyWriter<TWriter> _writer = writer;

    /// <summary>The detail lookup table selected for this block.</summary>
    private ReadOnlySpan<uint> _remainingCoefficientCodes;

    /// <inheritdoc/>
    static bool IJpegHuffmanSink.ConsumesRawBits => true;

    /// <summary>Aligns the last interval and commits the final scan bytes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Finish() => _writer.Finish();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpegHuffmanSink.WriteAverage(int pair, int category, int value)
    {
        var code = _codes[(pair * JpegEncoderTables.Alphabet) + category];
        _writer.Write(code, JpegEncoderBlock.Magnitude(value, category), category);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpegHuffmanSink.SelectDetail(int pair) =>
        _remainingCoefficientCodes = _codes.Slice((pair + JpegEncoderTables.TablePairs) * JpegEncoderTables.Alphabet, JpegEncoderTables.Alphabet);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpegHuffmanSink.WriteDetail(int symbol, int value, int category) =>
        _writer.Write(_remainingCoefficientCodes[symbol], JpegEncoderBlock.Magnitude(value, category), category);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpegHuffmanSink.WriteBits(uint bits, int length) => _writer.WriteBits(bits, length);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpegRestartSink.Restart(int index) => _writer.Restart(index);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpegEncoderBlockSink.WriteBlock(scoped ReadOnlySpan<int> coefficients, int pair, scoped ref int predictor) =>
        JpegEncoderBlock.Write(ref this, coefficients, pair, ref predictor);
}
