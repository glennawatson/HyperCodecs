// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex S table detection, quantization, and unambiguous output.</summary>
public sealed class H263AlternativeInterTests
{
    /// <summary>The quantizer used for the test residuals.</summary>
    private const int Quantizer = 5;

    /// <summary>The first nonfinal Table I.2 code in the alternate block, without its sign.</summary>
    private const uint DenseCode = 0x23;

    /// <summary>The number of bits in the dense code, without its sign.</summary>
    private const int DenseCodeBits = 11;

    /// <summary>The final Table I.2 code in the alternate block, without its sign.</summary>
    private const uint FinalCode = 0x5F;

    /// <summary>The number of bits in the final code, without its sign.</summary>
    private const int FinalCodeBits = 12;

    /// <summary>The size needed for a coded test block and its padding.</summary>
    private const int BufferBytes = 32;

    /// <summary>Forces a Table 16 run past the block and checks ordinary inter inverse quantization.</summary>
    /// <param name="modifiedQuantization">Whether to precede the alternate codes with an escape only legal under Table I.2.</param>
    /// <returns>The selected table and coefficient checks.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadInter_StandardRunsOverflow_UsesAlternativeTable(bool modifiedQuantization)
    {
        const int EscapeRun = 14;
        const int ExpectedDenseCoefficient = 195;
        const int ExpectedFinalCoefficient = 105;
        Span<byte> output = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(output);
        if (modifiedQuantization)
        {
            const uint EscapeCode = 3;
            const int EscapeCodeBits = 7;
            const int RunBits = 6;
            const int LevelBits = 8;
            writer.Write(EscapeCode, EscapeCodeBits);
            writer.Write(0, 1);
            writer.Write(EscapeRun, RunBits); // Table 16 defines this event. Table I.2 does not.
            writer.Write(1, LevelBits);
        }

        WriteDenseBlock(ref writer);
        var reader = new MostSignificantBitReader(output[..writer.Complete()]);
        Span<int> coefficients = stackalloc int[JpegDiscreteCosineTransformOrder.Coefficients];
        coefficients.Clear();
        var last = H263Coefficients.ReadAlternativeInter(ref reader, coefficients, Quantizer, modifiedQuantization);
        const int FirstStandardRun = 24;
        var first = modifiedQuantization ? EscapeRun + 1 : 0;
        var scan = JpegDiscreteCosineTransformOrder.Zigzag;
        var firstCoefficient = coefficients[scan[first]];
        var secondCoefficient = coefficients[scan[first + 1]];
        const int ThirdOffset = 2;
        const int FourthOffset = 3;
        var thirdCoefficient = coefficients[scan[first + ThirdOffset]];
        var finalCoefficient = coefficients[scan[first + FourthOffset]];
        var clearedCoefficient = coefficients[scan[first + FirstStandardRun]];
        await Assert.That(last).IsEqualTo(first + FourthOffset);
        await Assert.That(firstCoefficient).IsEqualTo(ExpectedDenseCoefficient);
        await Assert.That(secondCoefficient).IsEqualTo(-ExpectedDenseCoefficient);
        await Assert.That(thirdCoefficient).IsEqualTo(ExpectedDenseCoefficient);
        await Assert.That(finalCoefficient).IsEqualTo(ExpectedFinalCoefficient);
        await Assert.That(clearedCoefficient).IsEqualTo(0);
    }

    /// <summary>Checks that the writer selects Table I.2 only if the output is shorter and distinguishable.</summary>
    /// <param name="includeAllCoefficients">Whether the ordinary table would run past the block.</param>
    /// <returns>The wire code comparison.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriteInter_OnlyUnambiguousAlternateCodesMayBeUsed(bool includeAllCoefficients)
    {
        const int DenseLevel = 19;
        const int FinalLevel = 10;
        const int FullLastPosition = 3;
        Span<int> coefficients = stackalloc int[JpegDiscreteCosineTransformOrder.Coefficients];
        coefficients.Clear();
        var scan = JpegDiscreteCosineTransformOrder.Zigzag;
        coefficients[0] = DenseLevel;
        coefficients[scan[1]] = includeAllCoefficients ? -DenseLevel : 1;
        if (includeAllCoefficients)
        {
            const int ThirdPosition = FullLastPosition - 1;
            coefficients[scan[ThirdPosition]] = DenseLevel;
            coefficients[scan[FullLastPosition]] = FinalLevel;
        }

        var last = includeAllCoefficients ? FullLastPosition : 1;
        Span<byte> observed = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(observed);
        H263CoefficientWriter.WriteInter(ref writer, coefficients, last, alternativeInterCodes: true);
        Span<byte> expected = stackalloc byte[BufferBytes];
        var reference = new MostSignificantBitWriter(expected);
        if (includeAllCoefficients)
        {
            WriteDenseBlock(ref reference);
        }
        else
        {
            H263CoefficientWriter.WriteEvents(ref reference, coefficients, 0, last);
        }

        var matches = observed[..writer.Complete()].SequenceEqual(expected[..reference.Complete()]);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks that interpreting the final code at zigzag position 63 is still valid under Table 16.</summary>
    /// <param name="lastPosition">The actual position of the final alternative coefficient.</param>
    /// <param name="mayUseAlternativeTable">Whether the Table 16 interpretation falls outside the block.</param>
    /// <returns>The table selection check.</returns>
    [Test]
    [Arguments(15, false)]
    [Arguments(10, true)]
    public async Task WriteInter_RequiresAStandardPositionBeyondTheBlock(int lastPosition, bool mayUseAlternativeTable)
    {
        const int DenseLevel = 19;
        Span<int> coefficients = stackalloc int[JpegDiscreteCosineTransformOrder.Coefficients];
        coefficients.Clear();
        coefficients[0] = DenseLevel;
        coefficients[JpegDiscreteCosineTransformOrder.Zigzag[1]] = -DenseLevel;
        coefficients[JpegDiscreteCosineTransformOrder.Zigzag[lastPosition]] = 1;
        var usesAlternate = H263AlternativeInterCodes.IsShorter(coefficients, lastPosition);
        await Assert.That(usesAlternate).IsEqualTo(mayUseAlternativeTable);
    }

    /// <summary>Writes the four codes of an alternate block without consulting the production code tables.</summary>
    /// <param name="writer">The output positioned at the first dense event.</param>
    private static void WriteDenseBlock(scoped ref MostSignificantBitWriter writer)
    {
        const int PositiveDense = (int)DenseCode << 1;
        writer.Write(PositiveDense, DenseCodeBits + 1);
        writer.Write(PositiveDense | 1, DenseCodeBits + 1);
        writer.Write(PositiveDense, DenseCodeBits + 1);
        writer.Write(FinalCode << 1, FinalCodeBits + 1);
    }
}
