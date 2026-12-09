// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Supplies entropy descriptions, written bit by bit, that a JPEG XL Modular group must reject.</summary>
public static class JpegXlEntropyCases
{
    /// <summary>The width of a four-way selector.</summary>
    private const int Selector = 0x02;

    /// <summary>The first-run selector that is followed by a custom threshold.</summary>
    private const uint CustomThresholdSelector = 0x03;

    /// <summary>The number of intermediate code length entries.</summary>
    private const int LengthEntries = 0x12;

    /// <summary>The width of the alphabet exponent field.</summary>
    private const int ExponentBits = 0x04;

    /// <summary>The width of the split exponent field of a prefix coded alphabet.</summary>
    private const int PrefixSplitBits = 0x04;

    /// <summary>The split exponent that makes every prefix token a literal.</summary>
    private const uint PrefixLiteralSplit = 0x0F;

    /// <summary>The width of the split exponent field of a numeral system coded alphabet.</summary>
    private const int AnsSplitBits = 0x03;

    /// <summary>The split exponent that makes every numeral system token a literal.</summary>
    private const uint AnsLiteralSplit = 0x05;

    /// <summary>The width of the numeral system initial state.</summary>
    private const int StateBits = 0x20;

    /// <summary>The intermediate length symbol that repeats a zero length.</summary>
    private const int RepeatZero = 0x11;

    /// <summary>The largest alphabet exponent, which no prefix code can use.</summary>
    private const uint LargestExponent = 0x0F;

    /// <summary>The number of contexts of a prediction tree.</summary>
    private const int TreeContexts = 0x06;

    /// <summary>The width of the repeat code field of a histogram category.</summary>
    private const int CategoryBits = 0x03;

    /// <summary>The category code that, with a clear extension bit, selects the extended categories.</summary>
    private const uint ExtendedCategory = 1;

    /// <summary>Gets the order in which the intermediate code lengths are stored.</summary>
    private static ReadOnlySpan<byte> LengthOrder => [0x01, 0x02, 0x03, 0x04, 0x00, 0x05, 0x11, 0x06, 0x10, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F];

    /// <summary>Supplies prefix coded residual entropy descriptions that must be rejected.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlStreamCase>> InvalidResiduals()
    {
        yield return static () => new("no code lengths", static bits =>
        {
            WritePrefixStart(bits, 1, 0);
            bits.Write(0, Selector);
            WriteLengths(bits);
        });
        yield return static () => new("alphabet larger than a prefix code allows", static bits =>
        {
            WritePrefixStart(bits, LargestExponent, 0);
            bits.Write(0, Selector);
        });
        yield return static () => new("incomplete length code", static bits =>
        {
            WritePrefixStart(bits, 1, 0);
            bits.Write(0, Selector);
            WriteLengths(bits, 0, 1);
        });
        yield return static () => new("incomplete distribution", static bits =>
        {
            WritePrefixStart(bits, 0x03, 0x06);
            bits.Write(0, Selector);
            WriteLengths(bits, 0x04);
        });
        yield return static () => new("repeat past the alphabet", static bits =>
        {
            WritePrefixStart(bits, 0, 0);
            bits.Write(0, Selector);
            WriteLengths(bits, RepeatZero);
            bits.Write(0, CategoryBits);
        });
        yield return static () => new("simple code that repeats a symbol", static bits =>
        {
            WritePrefixStart(bits, 1, 1);
            bits.Write(1, Selector);
            bits.Write(1, Selector);
            bits.Write(0, Selector);
            bits.Write(0, Selector);
        });
        yield return static () => new("simple code with a symbol past the alphabet", static bits =>
        {
            WritePrefixStart(bits, 1, 0);
            bits.Write(1, Selector);
            bits.Write(0, Selector);
            bits.Write(0x03, Selector);
        });
    }

    /// <summary>Supplies numeral system residual entropy descriptions that must be rejected.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXlStreamCase>> InvalidNumeralSystemResiduals()
    {
        yield return static () => new("numeral system precision out of range", static bits =>
        {
            WriteAnsStart(bits, 1);
            bits.Write(0, 1);
            bits.Write(0, 1);
            bits.Write(1, 1);
            bits.Write(1, 1);
            bits.Write(1, 1);
            bits.Write(0x07, CategoryBits);
        });
        yield return static () => new("numeral system counts that are all repeats", static bits =>
        {
            WriteAnsLogarithmsStart(bits, 0);
            WriteRepeatCategory(bits);
            bits.Write(0, 1);
        });
        yield return static () => new("numeral system omitted count that is repeated", static bits =>
        {
            WriteAnsLogarithmsStart(bits, 1);
            bits.Write(0, CategoryBits);
            WriteRepeatCategory(bits);
            bits.Write(0, 1);
        });
    }

    /// <summary>Writes the entropy description of a prediction tree of one leaf, coded as one numeral system symbol.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="state">The initial numeral system state.</param>
    internal static void WriteSingleSymbolTree(JpegXlTestBits bits, uint state)
    {
        WriteAnsStart(bits, TreeContexts);
        bits.Write(1, 1);
        bits.Write(0, 1);
        bits.Write(0, 1);
        bits.Write(state, StateBits);
    }

    /// <summary>Writes the entropy description of a residual stream with LZ77 runs of a fixed-width prefix code.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="custom">Whether the first run token is given as a custom value rather than the standard one.</param>
    /// <param name="log">The width of every code.</param>
    internal static void WriteRunResiduals(JpegXlTestBits bits, bool custom, int log) => WriteRunResiduals(bits, custom, log, 0);

    /// <summary>Writes the entropy description of a residual stream with LZ77 runs and a chosen shortest-run selector.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="custom">Whether the first run token is given as a custom value rather than the standard one.</param>
    /// <param name="log">The width of every code.</param>
    /// <param name="minimumSelector">The selector of the shortest run length, where three adds eight extra bits.</param>
    internal static void WriteRunResiduals(JpegXlTestBits bits, bool custom, int log, uint minimumSelector) =>
        WriteRunResiduals(bits, custom ? CustomThresholdSelector : 0, log, minimumSelector);

    /// <summary>Writes the entropy description of a residual stream with LZ77 runs and chosen first-run and shortest-run selectors.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="thresholdSelector">The selector of the first run token, where three adds a custom value.</param>
    /// <param name="log">The width of every code.</param>
    /// <param name="minimumSelector">The selector of the shortest run length, where three adds eight extra bits.</param>
    internal static void WriteRunResiduals(JpegXlTestBits bits, uint thresholdSelector, int log, uint minimumSelector)
    {
        const uint ExtraBitsSelector = 0x03;
        const int MinimumExtraBits = 8;
        const uint CustomThreshold = 0xD8;
        const int CustomBits = 0x0F;
        const uint RunLengthSplit = 0x08;
        const int RunLengthSplitBits = 0x04;
        bits.Write(1, 1);
        bits.Write(thresholdSelector, Selector);
        if (thresholdSelector == CustomThresholdSelector)
        {
            bits.Write(CustomThreshold, CustomBits);
        }

        bits.Write(minimumSelector, Selector);
        if (minimumSelector == ExtraBitsSelector)
        {
            bits.Write(0, MinimumExtraBits);
        }

        bits.Write(RunLengthSplit, RunLengthSplitBits);
        bits.Write(1, 1);
        bits.Write(0, Selector);
        bits.Write(1, 1);
        bits.Write(PrefixLiteralSplit, PrefixSplitBits);
        JpegXlTestGroup.WriteFixedCode(bits, log);
    }

    /// <summary>Writes the start of a prefix coded entropy description up to its first code.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="exponent">The exponent of the alphabet size.</param>
    /// <param name="extra">The extra bits of the alphabet size.</param>
    private static void WritePrefixStart(JpegXlTestBits bits, uint exponent, uint extra)
    {
        bits.Write(0, 1);
        bits.Write(1, 1);
        bits.Write(PrefixLiteralSplit, PrefixSplitBits);
        bits.Write(1, 1);
        bits.Write(exponent, ExponentBits);
        bits.Write(extra, (int)exponent);
    }

    /// <summary>Writes the intermediate code lengths, giving each listed symbol a length of four.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="symbols">The symbols that have a length.</param>
    private static void WriteLengths(JpegXlTestBits bits, params int[] symbols)
    {
        for (var index = 0; index < LengthEntries; index++)
        {
            bits.Write(symbols.Contains(LengthOrder[index]) ? 1U : 0, Selector);
        }
    }

    /// <summary>Writes the start of a numeral system coded entropy description for one distribution.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="contexts">The number of contexts.</param>
    private static void WriteAnsStart(JpegXlTestBits bits, int contexts)
    {
        bits.Write(0, 1);
        if (contexts > 1)
        {
            bits.Write(1, 1);
            bits.Write(0, Selector);
        }

        bits.Write(0, 1);
        bits.Write(0, Selector);
        bits.Write(AnsLiteralSplit, AnsSplitBits);
    }

    /// <summary>Writes a numeral system histogram up to the first count category, in the logarithmic form.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="lengthSelector">The size of the number of coded counts, where zero gives four and one gives five.</param>
    private static void WriteAnsLogarithmsStart(JpegXlTestBits bits, uint lengthSelector)
    {
        WriteAnsStart(bits, 1);
        bits.Write(0, 1);
        bits.Write(0, 1);
        bits.Write(0, 1);
        bits.Write(1, 1);
        bits.Write(lengthSelector, CategoryBits);
        if (lengthSelector != 0)
        {
            bits.Write(0, 1);
        }
    }

    /// <summary>Writes the histogram category that repeats the previous count.</summary>
    /// <param name="bits">The writer.</param>
    private static void WriteRepeatCategory(JpegXlTestBits bits)
    {
        bits.Write(ExtendedCategory, CategoryBits);
        bits.Write(0, 1);
        bits.Write(0, 1);
        bits.Write(0, 1);
        bits.Write(1, 1);
    }
}
