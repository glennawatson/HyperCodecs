// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.JpegXr;

/// <summary>Writes a YUV444 macroblock's average syntax from T.832 sections 8.7.11 to 8.7.14.</summary>
internal static class JpegXrAverageEntropyEncoder
{
    /// <summary>The smallest level represented by the escape symbol.</summary>
    private const int EscapeStart = 18;

    /// <summary>The smallest width of an escaped magnitude extension.</summary>
    private const int EscapeMinimumWidth = 4;

    /// <summary>The width of FIXED_NUM when no extension is necessary.</summary>
    private const int EscapeWidthBits = 4;

    /// <summary>The offset common to all escaped levels.</summary>
    private const int EscapeBias = 2;

    /// <summary>Writes a macroblock's signed residuals and advances its adaptive models.</summary>
    /// <param name="output">The writer positioned at the macroblock's joint presence code.</param>
    /// <param name="residuals">The signed differences between coefficients and their predictors.</param>
    /// <param name="luma">The adaptive luma model.</param>
    /// <param name="chroma">The model shared by both chroma channels.</param>
    internal static void Write(
        scoped ref JpegXrEntropyOutput output,
        JpegXrCoefficients residuals,
        ref JpegXrAverageEntropyAverageModel luma,
        ref JpegXrAverageEntropyAverageModel chroma)
    {
        var (lumaCoefficient, firstChroma, secondChroma) = residuals;
        var haveLuma = (Math.Abs(lumaCoefficient) >> luma.Bits) != 0 ? JpegXrAverageEntropy.LumaMask : 0;
        var haveFirstChroma = (Math.Abs(firstChroma) >> chroma.Bits) != 0 ? JpegXrAverageEntropy.FirstChromaMask : 0;
        var presence = haveLuma | haveFirstChroma | ((Math.Abs(secondChroma) >> chroma.Bits) != 0 ? 1 : 0);
        output.Write(JpegXrAverageCodebook.PresenceCodes[presence], JpegXrAverageCodebook.PresenceLengths[presence]);
        WriteCoefficient(ref output, lumaCoefficient, ref luma);
        WriteCoefficient(ref output, firstChroma, ref chroma);
        WriteCoefficient(ref output, secondChroma, ref chroma);
        JpegXrAverageEntropy.UpdateColourModels(presence, ref luma, ref chroma);
    }

    /// <summary>Writes a coefficient's optional level, fixed refinement bits, and sign.</summary>
    /// <param name="output">The tile's entropy writer.</param>
    /// <param name="coefficient">One signed quantized residual.</param>
    /// <param name="model">The component group's level table and refinement width.</param>
    private static void WriteCoefficient(scoped ref JpegXrEntropyOutput output, int coefficient, ref JpegXrAverageEntropyAverageModel model)
    {
        var magnitude = Math.Abs(coefficient);
        var high = magnitude >> model.Bits;
        if (high != 0)
        {
            WriteLevel(ref output, high + 1, ref model);
        }

        output.Write((uint)magnitude & ((1U << model.Bits) - 1), model.Bits);
        if (magnitude != 0)
        {
            output.Write(coefficient < 0 ? 1U : 0, 1);
        }
    }

    /// <summary>Emits the selected absolute-level prefix and its magnitude extension.</summary>
    /// <param name="output">The tile's entropy writer.</param>
    /// <param name="level">The positive high portion plus the mandatory level offset.</param>
    /// <param name="model">The adaptive prefix table model.</param>
    private static void WriteLevel(scoped ref JpegXrEntropyOutput output, int level, ref JpegXrAverageEntropyAverageModel model)
    {
        var bases = JpegXrAverageCodebook.LevelBase;
        var symbol = FindLevelSymbol(level, bases);
        var lengths = model.SecondTable ? JpegXrAverageCodebook.LevelLengths1 : JpegXrAverageCodebook.LevelLengths0;
        var codes = model.SecondTable ? JpegXrAverageCodebook.LevelCodes1 : JpegXrAverageCodebook.LevelCodes0;
        output.Write(codes[symbol], lengths[symbol]);
        model = JpegXrAverageEntropy.ObserveLevel(model, symbol);
        if (symbol == bases.Length)
        {
            WriteEscape(ref output, level);
            return;
        }

        output.Write((uint)(level - bases[symbol]), JpegXrAverageCodebook.LevelRefinement[symbol]);
    }

    /// <summary>Finds the largest base that fits the level, or the escape symbol.</summary>
    /// <param name="level">The positive encoded magnitude before refinement.</param>
    /// <param name="bases">The sorted bases of non-escape symbols.</param>
    /// <returns>The level symbol for either adaptive code table.</returns>
    private static int FindLevelSymbol(int level, ReadOnlySpan<byte> bases)
    {
        if (level >= EscapeStart)
        {
            return bases.Length;
        }

        var symbol = bases.Length - 1;
        while (bases[symbol] > level)
        {
            symbol--;
        }

        return symbol;
    }

    /// <summary>Writes the escape fields for a level within the range of 8-bit block predictors.</summary>
    /// <param name="output">The tile's entropy writer.</param>
    /// <param name="level">The level represented by the escape code.</param>
    private static void WriteEscape(scoped ref JpegXrEntropyOutput output, int level)
    {
        var normalized = (uint)(level - EscapeBias);
        var width = BitOperations.Log2(normalized);

        // A DC-only RGB residual has magnitude at most 255 * 16 * 2, so FIXED_NUM never overflows.
        output.Write((uint)(width - EscapeMinimumWidth), EscapeWidthBits);
        output.Write(normalized - (1U << width), width);
    }
}
