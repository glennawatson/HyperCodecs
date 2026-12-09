// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Holds a deferred end-of-band run and its ordered refinement bits.</summary>
internal ref struct JpegDetailEndRun
{
    /// <summary>The maximum number of nonempty correction words in one run.</summary>
    private const int CorrectionWords = 64;

    /// <summary>The deferred correction word for each contributing block.</summary>
    private CorrectionBuffer _corrections;

    /// <summary>The number of blocks in the pending run.</summary>
    private int _blocks;

    /// <summary>The number of correction words in use.</summary>
    private int _count;

    /// <summary>Counts a trailing end of band, flushing when the run or scratch is full.</summary>
    /// <typeparam name="TSink">The Huffman symbol consumer.</typeparam>
    /// <param name="sink">The consumer to call when the run is complete.</param>
    /// <param name="limit">The largest run supported by the active table.</param>
    /// <param name="history">The coefficients that receive a correction bit at the end of the band.</param>
    /// <param name="corrections">The coefficient positions with a set correction bit.</param>
    internal void Delay<TSink>(scoped ref TSink sink, int limit, ulong history, ulong corrections)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        _blocks++;
        if (history != 0)
        {
            // The histogram needs the same flush boundary, but not the correction bits themselves.
            if (TSink.ConsumesRawBits)
            {
                _corrections.AsSpan()[_count] = JpegDetailCorrectionBits.Pack(history, corrections);
            }

            _count++;
        }

        if (_blocks != limit && _count < CorrectionWords)
        {
            return;
        }

        Flush(ref sink);
    }

    /// <summary>Writes any pending end-of-band code, followed by its correction bits (T.81 Table G.1 and G.1.2.3).</summary>
    /// <typeparam name="TSink">The Huffman symbol consumer.</typeparam>
    /// <param name="sink">The active entropy or histogram sink.</param>
    internal void Flush<TSink>(scoped ref TSink sink)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        if (_blocks == 0)
        {
            return;
        }

        var extra = JpegEncoderBlock.Category(_blocks) - 1;
        sink.WriteDetail(extra << JpegHeader.NibbleBits, _blocks - (1 << extra), extra);
        if (TSink.ConsumesRawBits)
        {
            foreach (var word in _corrections.AsSpan()[.._count])
            {
                JpegDetailCorrectionBits.Write(ref sink, word);
            }
        }

        _blocks = 0;
        _count = 0;
    }

    /// <summary>Stores ordered correction words without renting or allocating an array.</summary>
    [InlineArray(CorrectionWords)]
    private struct CorrectionBuffer
    {
        /// <summary>The first word in the compiler's inline buffer.</summary>
        private ulong _word;

        /// <summary>Gets the buffer's words.</summary>
        /// <returns>The words, backed by this buffer.</returns>
        [UnscopedRef]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Span<ulong> AsSpan() => MemoryMarshal.CreateSpan(ref _word, CorrectionWords);
    }
}
