// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Packs raw detail correction bits for suffixes and end-of-band runs (T.81 G.1.2.3).</summary>
internal static class JpegDetailCorrectionBits
{
    /// <summary>The bit count accepted in a single entropy write.</summary>
    private const int WordBits = sizeof(uint) * 8;

    /// <summary>Packs correction bits in zigzag order, with a leading sentinel that preserves zero bits.</summary>
    /// <param name="history">The coefficients that receive a correction bit.</param>
    /// <param name="corrections">The coefficient positions with a set correction bit.</param>
    /// <returns>The correction bits below a single leading sentinel bit.</returns>
    internal static ulong Pack(ulong history, ulong corrections)
    {
        var word = 1UL;
        while (history != 0)
        {
            var index = BitOperations.TrailingZeroCount(history);
            word = (word << 1) | ((corrections >> index) & 1UL);
            history &= history - 1;
        }

        return word;
    }

    /// <summary>Writes a packed correction word without its leading sentinel.</summary>
    /// <typeparam name="TSink">The entropy or histogram sink.</typeparam>
    /// <param name="sink">The consumer of the raw bits.</param>
    /// <param name="word">The correction bits below their sentinel.</param>
    internal static void Write<TSink>(scoped ref TSink sink, ulong word)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var bits = BitOperations.Log2(word);
        if (bits == 0)
        {
            return;
        }

        var payload = word ^ (1UL << bits);
        if (bits > WordBits)
        {
            sink.WriteBits((uint)(payload >> WordBits), bits - WordBits);
            bits = WordBits;
        }

        sink.WriteBits((uint)payload, bits);
    }

    /// <summary>Writes the selected raw corrections only when producing entropy output.</summary>
    /// <typeparam name="TSink">The entropy or histogram sink.</typeparam>
    /// <param name="sink">The consumer of the raw bits.</param>
    /// <param name="history">The positions that receive a correction bit.</param>
    /// <param name="corrections">The positions with a set correction bit.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteForMask<TSink>(scoped ref TSink sink, ulong history, ulong corrections)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        if (!TSink.ConsumesRawBits || history == 0)
        {
            return;
        }

        Write(ref sink, Pack(history, corrections));
    }
}
