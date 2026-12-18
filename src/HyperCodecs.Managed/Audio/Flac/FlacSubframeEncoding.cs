// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Flac;

/// <summary>Chooses and writes constant, verbatim and fixed predictor subframes from RFC 9639 §9.2.</summary>
internal static class FlacSubframeEncoding
{
    /// <summary>The plan sentinel for a repeated sample.</summary>
    private const int Constant = -2;

    /// <summary>The plan sentinel for uncompressed samples.</summary>
    private const int Verbatim = -1;

    /// <summary>The 8-bit header of a verbatim subframe before its wasted-bit flag.</summary>
    private const int VerbatimHeader = 0x02;

    /// <summary>The first fixed subframe type shifted into the 8-bit header.</summary>
    private const int FixedHeader = 0x10;

    /// <summary>The fixed part of a subframe header length.</summary>
    private const int HeaderBits = 8;

    /// <summary>The number of bits in a signed PCM word.</summary>
    private const int WordBits = 32;

    /// <summary>The residual coding method width.</summary>
    private const int MethodBits = 2;

    /// <summary>The bits of the residual partition order and a narrow Rice parameter.</summary>
    private const int ShortParameterBits = 4;

    /// <summary>The bits of a wide Rice parameter and the raw residual width.</summary>
    private const int LongParameterBits = 5;

    /// <summary>The reserved parameter that means the residual is escaped.</summary>
    private const int Escape = (1 << ShortParameterBits) - 1;

    /// <summary>The maximum regular Rice parameter.</summary>
    private const int LargestRice = (1 << LongParameterBits) - 2;

    /// <summary>Selects a plan no larger than storing the samples verbatim.</summary>
    /// <param name="samples">The samples for a single channel.</param>
    /// <param name="bits">The bit depth of that channel before removing wasted bits.</param>
    /// <returns>The selected subframe plan.</returns>
    internal static FlacSubframePlan Choose(ReadOnlySpan<int> samples, int bits)
    {
        if (!samples.ContainsAnyExcept(samples[0]))
        {
            return new(Constant, 0, 0, 0, HeaderBits + bits);
        }

        var wasted = CountWasted(samples);
        var depth = bits - wasted;
        var header = HeaderBits + wasted;
        var best = new FlacSubframePlan(Verbatim, wasted, 0, 0, header + (depth * samples.Length));
        var lastOrder = Math.Min(FlacFixedEncoding.MaximumOrder, samples.Length - 1);
        for (var order = 0; order <= lastOrder; order++)
        {
            var statistics = FlacFixedEncoding.Measure(samples, order, wasted, depth);
            if (statistics.Sum < 0)
            {
                continue;
            }

            best = Consider(in best, statistics, order, depth, samples.Length - order, header);
        }

        return best;
    }

    /// <summary>Writes a complete planned subframe without introducing padding between channels.</summary>
    /// <param name="writer">The frame's bit writer.</param>
    /// <param name="samples">The samples for the selected channel.</param>
    /// <param name="bits">The bit depth of the original channel.</param>
    /// <param name="plan">The selected subframe coding.</param>
    internal static void Write(ref MostSignificantBitWriter writer, ReadOnlySpan<int> samples, int bits, in FlacSubframePlan plan)
    {
        var header = plan.Order switch
        {
            Constant => 0,
            Verbatim => VerbatimHeader,
            _ => FixedHeader | (plan.Order << 1),
        };
        writer.Write((uint)(header | (plan.Wasted == 0 ? 0 : 1)), HeaderBits);
        if (plan.Wasted != 0)
        {
            writer.Write(1, plan.Wasted);
        }

        var depth = bits - plan.Wasted;
        var warmup = plan.Order switch
        {
            Constant => 1,
            Verbatim => samples.Length,
            _ => plan.Order,
        };
        WriteSamples(ref writer, samples[..warmup], depth, plan.Wasted);
        if (plan.Order >= 0)
        {
            WriteResidual(ref writer, samples, in plan);
        }
    }

    /// <summary>Compares Rice and raw residual costs without retaining a residual plane.</summary>
    /// <param name="best">The smallest plan selected so far.</param>
    /// <param name="statistics">The measured folded residuals.</param>
    /// <param name="order">The number of preceding samples in the predictor.</param>
    /// <param name="depth">The coded channel depth.</param>
    /// <param name="count">The number of residuals after the warm-up.</param>
    /// <param name="header">The subframe header and wasted-bit count length.</param>
    /// <returns>The smallest plan including this predictor.</returns>
    private static FlacSubframePlan Consider(in FlacSubframePlan best, FlacResidualStatistics statistics, int order, int depth, int count, int header)
    {
        var parameter = Math.Min(LargestRice, BitOperations.Log2((ulong)statistics.Sum / (uint)count));
        var prefix = header + (order * depth) + MethodBits + ShortParameterBits;
        var parameterBits = parameter < Escape ? ShortParameterBits : LongParameterBits;

        // Shifting the sum cannot underestimate the sum of the individually shifted quotients.
        var rice = prefix + parameterBits + ((long)count * (parameter + 1)) + (statistics.Sum >> parameter);
        var rawWidth = WordBits - BitOperations.LeadingZeroCount(statistics.Maximum);
        var raw = prefix + ShortParameterBits + LongParameterBits + (count * rawWidth);
        if (rawWidth < WordBits && raw < rice)
        {
            return raw < best.Bits ? new(order, best.Wasted, -1, rawWidth, raw) : best;
        }

        return rice < best.Bits ? new(order, best.Wasted, parameter, 0, (int)rice) : best;
    }

    /// <summary>Counts the common zero bits with a vector OR reduction and scalar tail.</summary>
    /// <param name="samples">The nonconstant samples of a channel.</param>
    /// <returns>The common trailing zero bits.</returns>
    private static int CountWasted(ReadOnlySpan<int> samples)
    {
        var vector = Vector<int>.Zero;
        var index = 0;
        var width = Vector<int>.Count;
        if (Vector.IsHardwareAccelerated)
        {
            for (; index <= samples.Length - width; index += width)
            {
                vector |= new Vector<int>(samples[index..]);
            }
        }

        var bits = 0;
        for (var lane = 0; lane < width; lane++)
        {
            bits |= vector[lane];
        }

        for (; index < samples.Length; index++)
        {
            bits |= samples[index];
        }

        return BitOperations.TrailingZeroCount(bits);
    }

    /// <summary>Writes uncompressed samples at their declared width.</summary>
    /// <param name="writer">The frame's bit writer.</param>
    /// <param name="samples">The initial or verbatim samples.</param>
    /// <param name="depth">The coded sample depth.</param>
    /// <param name="wasted">The zero low bits removed before writing.</param>
    private static void WriteSamples(ref MostSignificantBitWriter writer, ReadOnlySpan<int> samples, int depth, int wasted)
    {
        if (depth == WordBits && writer.TryWriteBigEndianWords(samples))
        {
            return;
        }

        var mask = uint.MaxValue >> (WordBits - depth);
        foreach (var value in samples)
        {
            writer.Write((uint)(value >> wasted) & mask, depth);
        }
    }

    /// <summary>Writes one Rice or escaped residual partition.</summary>
    /// <param name="writer">The frame's bit writer.</param>
    /// <param name="samples">The channel samples used to reconstruct residuals.</param>
    /// <param name="plan">The chosen fixed-predictor plan.</param>
    private static void WriteResidual(ref MostSignificantBitWriter writer, ReadOnlySpan<int> samples, in FlacSubframePlan plan)
    {
        var method = plan.RiceParameter >= Escape ? 1 : 0;
        writer.Write((uint)method, MethodBits);
        writer.Write(0, ShortParameterBits);
        if (plan.RiceParameter >= 0)
        {
            writer.Write((uint)plan.RiceParameter, ShortParameterBits + method);
            WriteRice(ref writer, samples, in plan);
            return;
        }

        writer.Write(Escape, ShortParameterBits);
        writer.Write((uint)plan.RawWidth, LongParameterBits);
        if (plan.RawWidth == 0)
        {
            return;
        }

        var mask = uint.MaxValue >> (WordBits - plan.RawWidth);
        for (var index = plan.Order; index < samples.Length; index++)
        {
            var value = FlacFixedEncoding.Difference(samples, index, plan.Order, plan.Wasted);
            writer.Write((uint)value & mask, plan.RawWidth);
        }
    }

    /// <summary>Writes unary quotients and Rice remainders in a single store when they fit.</summary>
    /// <param name="writer">The frame's bit writer.</param>
    /// <param name="samples">The channel samples used to reconstruct residuals.</param>
    /// <param name="plan">The chosen predictor and Rice parameter.</param>
    private static void WriteRice(ref MostSignificantBitWriter writer, ReadOnlySpan<int> samples, in FlacSubframePlan plan)
    {
        var parameter = plan.RiceParameter;
        var stop = 1U << parameter;
        var remainderMask = stop - 1;
        for (var index = plan.Order; index < samples.Length; index++)
        {
            var residual = FlacFixedEncoding.Difference(samples, index, plan.Order, plan.Wasted);
            var folded = FlacFixedEncoding.Fold((int)residual);
            WriteRiceSymbol(ref writer, (int)(folded >> parameter), stop | (folded & remainderMask), parameter + 1);
        }
    }

    /// <summary>Writes a bounded Rice symbol with an optional long zero prefix.</summary>
    /// <param name="writer">The frame's bit writer.</param>
    /// <param name="quotient">The number of leading zeroes.</param>
    /// <param name="suffix">The stop bit followed by the remainder.</param>
    /// <param name="suffixLength">The number of bits in the suffix.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteRiceSymbol(ref MostSignificantBitWriter writer, int quotient, uint suffix, int suffixLength)
    {
        if (quotient > WordBits - suffixLength)
        {
            writer.WriteZeros(quotient);
            quotient = 0;
        }

        writer.Write(suffix, quotient + suffixLength);
    }
}
