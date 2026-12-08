// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.ProRes;

/// <summary>Writes differential DC and run-length AC data using SMPTE RDD 36 §7.1.1.</summary>
internal static class ProResCoefficientWriter
{
    /// <summary>The initial DC difference selecting the order-three codebook.</summary>
    private const int InitialAverageDifference = 3;

    /// <summary>The initial run selecting the order-zero codebook.</summary>
    private const int InitialRun = 4;

    /// <summary>The initial level symbol corresponds to magnitude two.</summary>
    private const int InitialLevel = 1;

    /// <summary>The order of the first DC symbol.</summary>
    private static readonly ProResGolombCode FirstAverage = ProResGolombCode.Exponential(5);

    /// <summary>Codebooks indexed by the saturated absolute value of the last DC difference, RDD 36 Table 9.</summary>
    private static readonly ProResGolombCode[] AverageCodes =
    [
        ProResGolombCode.Exponential(0),
        ProResGolombCode.Exponential(1),
        new(1, 2, 3),
        ProResGolombCode.Exponential(3),
    ];

    /// <summary>Codebooks indexed by the saturated previous AC run, RDD 36 Table 10.</summary>
    private static readonly ProResGolombCode[] RunCodes =
    [
        new(2, 0, 1), new(2, 0, 1), new(1, 0, 1), new(1, 0, 1),
        ProResGolombCode.Exponential(0),
        new(1, 1, 2), new(1, 1, 2), new(1, 1, 2), new(1, 1, 2),
        ProResGolombCode.Exponential(1), ProResGolombCode.Exponential(1), ProResGolombCode.Exponential(1),
        ProResGolombCode.Exponential(1), ProResGolombCode.Exponential(1), ProResGolombCode.Exponential(1),
        ProResGolombCode.Exponential(2),
    ];

    /// <summary>Codebooks indexed by the saturated previous AC level symbol, RDD 36 Table 11.</summary>
    private static readonly ProResGolombCode[] LevelCodes =
    [
        new(2, 0, 2), new(1, 0, 1), new(2, 0, 1),
        ProResGolombCode.Exponential(0),
        ProResGolombCode.Exponential(1), ProResGolombCode.Exponential(1),
        ProResGolombCode.Exponential(1), ProResGolombCode.Exponential(1),
        ProResGolombCode.Exponential(2),
    ];

    /// <summary>Writes one component stream and pads its final byte as in SMPTE RDD 36 §5.3.2.</summary>
    /// <param name="coefficients">The scanned coefficients in frequency order.</param>
    /// <param name="blocks">The count of initial DC coefficients.</param>
    /// <param name="destination">Space for the complete coded component.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int Write(ReadOnlySpan<int> coefficients, int blocks, Span<byte> destination)
    {
        var writer = new MostSignificantBitWriter(destination);
        WriteAverage(coefficients[..blocks], ref writer);
        WriteDetail(coefficients[blocks..], ref writer);
        return writer.Complete();
    }

    /// <summary>Writes DC coefficients using the last difference to choose the code and sign convention.</summary>
    /// <param name="coefficients">The DC coefficient of each component block.</param>
    /// <param name="writer">The component bitstream.</param>
    private static void WriteAverage(ReadOnlySpan<int> coefficients, scoped ref MostSignificantBitWriter writer)
    {
        var previous = coefficients[0];
        var previousDifference = InitialAverageDifference;
        FirstAverage.Write(ref writer, SignedSymbol(previous));
        foreach (var coefficient in coefficients[1..])
        {
            var difference = coefficient - previous;
            var codebook = AverageCodes[Math.Min(Math.Abs(previousDifference), AverageCodes.Length - 1)];
            codebook.Write(ref writer, SignedSymbol(previousDifference < 0 ? -difference : difference));
            previous = coefficient;
            previousDifference = difference;
        }
    }

    /// <summary>Writes each nonzero AC coefficient, leaving the trailing zero run implicit.</summary>
    /// <param name="coefficients">The coefficients after the DC values.</param>
    /// <param name="writer">The component bitstream.</param>
    private static void WriteDetail(ReadOnlySpan<int> coefficients, scoped ref MostSignificantBitWriter writer)
    {
        var previousRun = InitialRun;
        var previousLevel = InitialLevel;
        while (!coefficients.IsEmpty)
        {
            var run = coefficients.IndexOfAnyExcept(0);
            if (run < 0)
            {
                return;
            }

            var value = coefficients[run];
            var level = Math.Abs(value) - 1;
            RunCodes[Math.Min(previousRun, RunCodes.Length - 1)].Write(ref writer, (uint)run);
            LevelCodes[Math.Min(previousLevel, LevelCodes.Length - 1)].Write(ref writer, (uint)level);
            writer.Write(value < 0 ? 1U : 0, 1);
            previousRun = run;
            previousLevel = level;
            coefficients = coefficients[(run + 1)..];
        }
    }

    /// <summary>Maps negative coefficients to odd symbols and nonnegative ones to even symbols, RDD 36 Table 8.</summary>
    /// <param name="value">The signed value.</param>
    /// <returns>The codebook symbol.</returns>
    private static uint SignedSymbol(int value) => (uint)((value << 1) ^ (value < 0 ? -1 : 0));
}
