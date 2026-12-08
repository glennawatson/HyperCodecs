// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Tests;

/// <summary>Writes the forward probability description that starts a Zstandard finite-state table.</summary>
internal static class ZstandardDescriptionWriter
{
    /// <summary>The bits of the accuracy field.</summary>
    private const int AccuracyBits = 4;

    /// <summary>The smallest accuracy.</summary>
    private const int MinimumAccuracy = 5;

    /// <summary>The bits of each run of omitted symbols.</summary>
    private const int ZeroRunBits = 2;

    /// <summary>The run value that says another run follows.</summary>
    private const int ExtendedZeroRun = 3;

    /// <summary>The bias that lets a probability of minus one be written as zero.</summary>
    private const int ProbabilityBias = 1;

    /// <summary>The bias between the available mass and the count of short values.</summary>
    private const int ShortBias = 2;

    /// <summary>Writes a description whose accuracy field says one value and whose probabilities are those given.</summary>
    /// <param name="accuracy">The accuracy, from 5 to 20.</param>
    /// <param name="probabilities">The probability of each symbol, with minus one for a rare symbol, ending at the last symbol that is present.</param>
    /// <returns>The description bytes, padded to a byte.</returns>
    internal static byte[] Write(int accuracy, ReadOnlySpan<short> probabilities)
    {
        var writer = new LeastSignificantBitWriter().Bits(accuracy - MinimumAccuracy, AccuracyBits);
        var available = 1 << accuracy;
        for (var symbol = 0; symbol < probabilities.Length; symbol++)
        {
            var probability = probabilities[symbol];
            WriteProbability(writer, probability, available);
            available -= Math.Abs(probability);
            if (probability != 0)
            {
                continue;
            }

            var run = 0;
            while (symbol + 1 + run < probabilities.Length && probabilities[symbol + 1 + run] == 0)
            {
                run++;
            }

            WriteZeroRun(writer, run);
            symbol += run;
        }

        return writer.ToArray();
    }

    /// <summary>Writes one probability with the width the reader expects.</summary>
    /// <param name="writer">The bit writer.</param>
    /// <param name="probability">The probability.</param>
    /// <param name="available">The probability mass still unassigned.</param>
    private static void WriteProbability(LeastSignificantBitWriter writer, int probability, int available)
    {
        var lowWidth = BitOperations.Log2((uint)(available + 1));
        var threshold = 1 << lowWidth;
        var shortValues = (threshold << 1) - available - ShortBias;
        var value = probability + ProbabilityBias;
        if (value < shortValues)
        {
            _ = writer.Bits(value, lowWidth);
        }
        else if (value < threshold)
        {
            _ = writer.Bits(value, lowWidth + 1);
        }
        else
        {
            _ = writer.Bits(value + shortValues, lowWidth + 1);
        }
    }

    /// <summary>Writes the count of symbols with no probability that follow a zero.</summary>
    /// <param name="writer">The bit writer.</param>
    /// <param name="run">The number of omitted symbols.</param>
    private static void WriteZeroRun(LeastSignificantBitWriter writer, int run)
    {
        var remaining = run;
        while (remaining >= ExtendedZeroRun)
        {
            _ = writer.Bits(ExtendedZeroRun, ZeroRunBits);
            remaining -= ExtendedZeroRun;
        }

        _ = writer.Bits(remaining, ZeroRunBits);
    }
}
