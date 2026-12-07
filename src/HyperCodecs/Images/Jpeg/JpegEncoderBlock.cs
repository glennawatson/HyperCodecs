// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics.X86;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Huffman codes a quantised block using the sequential model in T.81 F.1.2.</summary>
internal static class JpegEncoderBlock
{
    /// <summary>The AC symbol for a run of sixteen zero coefficients.</summary>
    private const int ZeroRunSymbol = 0xF0;

    /// <summary>The number of zeros in a ZRL symbol.</summary>
    private const int ZeroRunLength = 16;

    /// <summary>The width of a signed coefficient register.</summary>
    private const int CoefficientBits = sizeof(int) * 8;

    /// <summary>Writes differential DC and run-length AC coefficients, retaining the component predictor.</summary>
    /// <typeparam name="TSink">The operation that consumes each Huffman symbol.</typeparam>
    /// <param name="sink">The consumer of the scan symbols.</param>
    /// <param name="coefficients">The quantised block in natural coefficient order.</param>
    /// <param name="pair">Zero for luminance or one for chrominance.</param>
    /// <param name="predictor">The DC value from the preceding block of this component.</param>
    internal static void Write<TSink>(
        scoped ref TSink sink,
        scoped ReadOnlySpan<int> coefficients,
        int pair,
        scoped ref int predictor)
        where TSink : IJpegHuffmanSink, allows ref struct
    {
        WriteDc(ref sink, coefficients[0], pair, ref predictor);
        sink.SelectAc(pair);
        if (Avx2.IsSupported)
        {
            WriteAcMask(ref sink, coefficients);
        }
        else
        {
            WriteAc(ref sink, coefficients);
        }
    }

    /// <summary>Writes a differential DC value (T.81 F.1.2.1 and G.1.2.1).</summary>
    /// <typeparam name="TSink">The Huffman symbol consumer.</typeparam>
    /// <param name="sink">The consumer of the DC symbol.</param>
    /// <param name="constantCoefficient">The current DC coefficient.</param>
    /// <param name="pair">The active table pair.</param>
    /// <param name="predictor">The preceding DC coefficient, updated on return.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteDc<TSink>(scoped ref TSink sink, int constantCoefficient, int pair, scoped ref int predictor)
        where TSink : IJpegHuffmanSink, allows ref struct
    {
        var difference = constantCoefficient - predictor;
        predictor = constantCoefficient;
        var category = Category(difference);
        sink.WriteDc(pair, category, difference);
    }

    /// <summary>Returns the number of extra bits needed by a signed coefficient or difference.</summary>
    /// <param name="value">The signed quantised coefficient or difference.</param>
    /// <returns>Zero for zero; otherwise, the bit width of the absolute value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Category(int value) => CoefficientBits - BitOperations.LeadingZeroCount((uint)Math.Abs(value));

    /// <summary>Encodes the positive or complemented negative magnitude from T.81 Table F.1.</summary>
    /// <param name="value">The signed quantised coefficient or difference.</param>
    /// <param name="category">The number of magnitude bits.</param>
    /// <returns>The right-aligned encoded bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Magnitude(int value, int category)
    {
        const int SignShift = CoefficientBits - 1;
        return unchecked((uint)(value + (value >> SignShift))) & ((1U << category) - 1);
    }

    /// <summary>Writes one nonzero AC coefficient and its preceding zero run (T.81 F.1.2.2.3).</summary>
    /// <typeparam name="TSink">The operation that consumes each Huffman symbol.</typeparam>
    /// <param name="sink">The consumer of the scan symbols.</param>
    /// <param name="coefficient">The next nonzero coefficient.</param>
    /// <param name="run">The number of zero coefficients since the previous symbol.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteAcValue<TSink>(scoped ref TSink sink, int coefficient, int run)
        where TSink : IJpegHuffmanSink, allows ref struct
    {
        while (run >= ZeroRunLength)
        {
            sink.WriteAc(ZeroRunSymbol, 0, 0);
            run -= ZeroRunLength;
        }

        var category = Category(coefficient);
        var symbol = (run << JpegHeader.NibbleBits) | category;
        sink.WriteAc(symbol, coefficient, category);
    }

    /// <summary>Skips zero coefficients with a bit per scan position.</summary>
    /// <typeparam name="TSink">The operation that consumes each Huffman symbol.</typeparam>
    /// <param name="sink">The consumer of the scan symbols.</param>
    /// <param name="coefficients">The quantised block in natural coefficient order.</param>
    private static void WriteAcMask<TSink>(scoped ref TSink sink, scoped ReadOnlySpan<int> coefficients)
        where TSink : IJpegHuffmanSink, allows ref struct
    {
        var order = JpegDctOrder.Zigzag;
        var remaining = JpegAcMask.Nonzero(coefficients);
        var previous = 0;
        while (remaining != 0)
        {
            var position = BitOperations.TrailingZeroCount(remaining);
            remaining &= remaining - 1;
            WriteAcValue(ref sink, coefficients[order[position]], position - previous - 1);
            previous = position;
        }

        if (previous != JpegDctOrder.Coefficients - 1)
        {
            sink.WriteAc(0, 0, 0);
        }
    }

    /// <summary>Writes AC symbols in zigzag order without an accelerated gather.</summary>
    /// <typeparam name="TSink">The operation that consumes each Huffman symbol.</typeparam>
    /// <param name="sink">The consumer of the scan symbols.</param>
    /// <param name="coefficients">The quantised block in natural coefficient order.</param>
    private static void WriteAc<TSink>(scoped ref TSink sink, scoped ReadOnlySpan<int> coefficients)
        where TSink : IJpegHuffmanSink, allows ref struct
    {
        var order = JpegDctOrder.Zigzag;
        var run = 0;
        for (var index = 1; index < order.Length; index++)
        {
            var coefficient = coefficients[order[index]];
            if (coefficient == 0)
            {
                run++;
                continue;
            }

            WriteAcValue(ref sink, coefficient, run);
            run = 0;
        }

        if (run == 0)
        {
            return;
        }

        sink.WriteAc(0, 0, 0);
    }
}
