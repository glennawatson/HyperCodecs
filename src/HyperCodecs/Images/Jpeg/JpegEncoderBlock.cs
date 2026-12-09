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
    /// <summary>The detail symbol for a run of sixteen zero coefficients.</summary>
    private const int ZeroRunSymbol = 0xF0;

    /// <summary>The number of zeros in a ZRL symbol.</summary>
    private const int ZeroRunLength = 16;

    /// <summary>The width of a signed coefficient register.</summary>
    private const int CoefficientBits = sizeof(int) * 8;

    /// <summary>Writes differential average and run-length detail coefficients, retaining the component predictor.</summary>
    /// <typeparam name="TSink">The operation that consumes each Huffman symbol.</typeparam>
    /// <param name="sink">The consumer of the scan symbols.</param>
    /// <param name="coefficients">The quantised block in natural coefficient order.</param>
    /// <param name="pair">Zero for luminance or one for chrominance.</param>
    /// <param name="predictor">The average value from the preceding block of this component.</param>
    internal static void Write<TSink>(
        scoped ref TSink sink,
        scoped ReadOnlySpan<int> coefficients,
        int pair,
        scoped ref int predictor)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        WriteAverage(ref sink, coefficients[0], pair, ref predictor);
        sink.SelectDetail(pair);
        if (Avx2.IsSupported)
        {
            WriteDetailMask(ref sink, coefficients);
        }
        else
        {
            WriteDetail(ref sink, coefficients);
        }
    }

    /// <summary>Writes a differential average value (T.81 F.1.2.1 and G.1.2.1).</summary>
    /// <typeparam name="TSink">The Huffman symbol consumer.</typeparam>
    /// <param name="sink">The consumer of the average symbol.</param>
    /// <param name="constantCoefficient">The current average coefficient.</param>
    /// <param name="pair">The active table pair.</param>
    /// <param name="predictor">The preceding average coefficient, updated on return.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteAverage<TSink>(scoped ref TSink sink, int constantCoefficient, int pair, scoped ref int predictor)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var difference = constantCoefficient - predictor;
        predictor = constantCoefficient;
        var category = Category(difference);
        sink.WriteAverage(pair, category, difference);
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

    /// <summary>Writes one nonzero detail coefficient and its preceding zero run (T.81 F.1.2.2.3).</summary>
    /// <typeparam name="TSink">The operation that consumes each Huffman symbol.</typeparam>
    /// <param name="sink">The consumer of the scan symbols.</param>
    /// <param name="coefficient">The next nonzero coefficient.</param>
    /// <param name="run">The number of zero coefficients since the previous symbol.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteDetailValue<TSink>(scoped ref TSink sink, int coefficient, int run)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        while (run >= ZeroRunLength)
        {
            sink.WriteDetail(ZeroRunSymbol, 0, 0);
            run -= ZeroRunLength;
        }

        var category = Category(coefficient);
        var symbol = (run << JpegHeader.NibbleBits) | category;
        sink.WriteDetail(symbol, coefficient, category);
    }

    /// <summary>Skips zero coefficients with a bit per scan position.</summary>
    /// <typeparam name="TSink">The operation that consumes each Huffman symbol.</typeparam>
    /// <param name="sink">The consumer of the scan symbols.</param>
    /// <param name="coefficients">The quantised block in natural coefficient order.</param>
    private static void WriteDetailMask<TSink>(scoped ref TSink sink, scoped ReadOnlySpan<int> coefficients)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var order = JpegDiscreteCosineTransformOrder.Zigzag;
        var remaining = JpegDetailMask.Nonzero(coefficients);
        var previous = 0;
        while (remaining != 0)
        {
            var position = BitOperations.TrailingZeroCount(remaining);
            remaining &= remaining - 1;
            WriteDetailValue(ref sink, coefficients[order[position]], position - previous - 1);
            previous = position;
        }

        if (previous != JpegDiscreteCosineTransformOrder.Coefficients - 1)
        {
            sink.WriteDetail(0, 0, 0);
        }
    }

    /// <summary>Writes detail symbols in zigzag order without an accelerated gather.</summary>
    /// <typeparam name="TSink">The operation that consumes each Huffman symbol.</typeparam>
    /// <param name="sink">The consumer of the scan symbols.</param>
    /// <param name="coefficients">The quantised block in natural coefficient order.</param>
    private static void WriteDetail<TSink>(scoped ref TSink sink, scoped ReadOnlySpan<int> coefficients)
        where TSink : struct, IJpegHuffmanSink, allows ref struct
    {
        var order = JpegDiscreteCosineTransformOrder.Zigzag;
        var run = 0;
        for (var index = 1; index < order.Length; index++)
        {
            var coefficient = coefficients[order[index]];
            if (coefficient == 0)
            {
                run++;
                continue;
            }

            WriteDetailValue(ref sink, coefficient, run);
            run = 0;
        }

        if (run == 0)
        {
            return;
        }

        sink.WriteDetail(0, 0, 0);
    }
}
