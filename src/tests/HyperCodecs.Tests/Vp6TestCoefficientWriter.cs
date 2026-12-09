// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Writes the coefficient tokens of test macroblocks, mirroring the decoder's contexts.</summary>
internal static class Vp6TestCoefficientWriter
{
    /// <summary>The coded index from which the second zero-run set applies.</summary>
    private const int SecondRunSetIndex = 6;

    /// <summary>The run from which six more bits follow.</summary>
    private const int LongRun = 9;

    /// <summary>The bits of a long run.</summary>
    private const int LongRunBits = 6;

    /// <summary>The first zero-run probability of the long run bits.</summary>
    private const int LongRunFirstNode = 8;

    /// <summary>The token number of the first category.</summary>
    private const int FirstCategoryToken = 5;

    /// <summary>The largest magnitude with its own token.</summary>
    private const int LargestPlainMagnitude = 4;

    /// <summary>The largest token whose extra bits are its number minus four.</summary>
    private const int LastShortCategoryToken = 9;

    /// <summary>The extra bits of the largest category.</summary>
    private const int LongestCategoryBits = 11;

    /// <summary>The magnitude coded by the "two" branch.</summary>
    private const int Two = 2;

    /// <summary>The magnitude of the "three" leaf.</summary>
    private const int Three = 3;

    /// <summary>The probability index that chooses between three and four.</summary>
    private const int ThreeOrFourNode = 5;

    /// <summary>The index of the run node.</summary>
    private const int RunNode = 1;

    /// <summary>The index of the "larger than one" node.</summary>
    private const int LargerNode = 2;

    /// <summary>The index of the category node.</summary>
    private const int CategoryNode = 3;

    /// <summary>The index of the "two" node.</summary>
    private const int TwoNode = 4;

    /// <summary>The bits of a short zero-block count.</summary>
    private const int ShortCountBits = 2;

    /// <summary>The smallest zero-block count that needs the medium form.</summary>
    private const int MediumCount = 2;

    /// <summary>The smallest zero-block count that needs the long form.</summary>
    private const int LongCount = 6;

    /// <summary>The smallest long zero-block count with the wider field.</summary>
    private const int WideCount = 10;

    /// <summary>The bits of the wider long count field.</summary>
    private const int WideCountBits = 6;

    /// <summary>Writes the six blocks of a macroblock with the range coder.</summary>
    /// <param name="stream">The coefficient stream.</param>
    /// <param name="probe">The decoder state the writer mirrors.</param>
    /// <param name="macroblock">The macroblock.</param>
    internal static void WriteRange(Vp6TestBoolStream stream, Vp6Stream probe, Vp6TestMacroblock macroblock)
    {
        for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
        {
            var leftSlot = Vp6Geometry.BlockLeftSlot[block];
            var aboveSlot = probe.AboveSlot[block];
            var context = probe.LeftNonZero[leftSlot] + probe.AboveNonZero[aboveSlot];
            var levels = macroblock.Levels.AsSpan(block * Vp6TestMacroblock.BlockLevels, Vp6TestMacroblock.BlockLevels);
            WriteRangeBlock(stream, probe.Model, block >= Vp6Geometry.LumaBlocks ? 1 : 0, context, levels);
            var nonZero = levels[0] != 0 ? (byte)1 : (byte)0;
            probe.LeftNonZero[leftSlot] = nonZero;
            probe.AboveNonZero[aboveSlot] = nonZero;
        }
    }

    /// <summary>Writes the six blocks of a macroblock with Huffman codes.</summary>
    /// <param name="bits">The coefficient partition.</param>
    /// <param name="probe">The decoder state the writer mirrors.</param>
    /// <param name="macroblock">The macroblock.</param>
    internal static void WriteHuffman(Vp6TestHuffmanBits bits, Vp6Stream probe, Vp6TestMacroblock macroblock)
    {
        for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
        {
            var levels = macroblock.Levels.AsSpan(block * Vp6TestMacroblock.BlockLevels, Vp6TestMacroblock.BlockLevels);
            WriteHuffmanBlock(bits, probe, block >= Vp6Geometry.LumaBlocks ? 1 : 0, levels, new(macroblock.ZeroBlockRuns[block], macroblock.CodesZeroFirst));
        }
    }

    /// <summary>Writes one block with the range coder.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="planeType">0 for luma, 1 for chroma.</param>
    /// <param name="context">The neighbour context.</param>
    /// <param name="levels">The levels by coded index.</param>
    private static void WriteRangeBlock(Vp6TestBoolStream stream, Vp6Model model, int planeType, int context, ReadOnlySpan<short> levels)
    {
        ReadOnlySpan<byte> tokens = model.FirstCoefficient.AsSpan(planeType * Vp6Tables.TokenNodeCount, Vp6Tables.TokenNodeCount);
        ReadOnlySpan<byte> nodes = model.FirstCoefficientContext.AsSpan(
            ((planeType * Vp6Tables.PreviousValueContextCount) + context) * Vp6Tables.FirstCoefficientContextNodeCount,
            Vp6Tables.FirstCoefficientContextNodeCount);
        var codeType = 1;
        var index = 0;
        while (true)
        {
            var run = WriteRangeToken(stream, model, tokens, nodes, levels, index, ref codeType);
            index += run;
            if (run == 0 || index >= Vp6Tables.BlockSize)
            {
                return;
            }

            tokens = model.LaterCoefficient.AsSpan(Vp6Model.LaterOffset(planeType, codeType, Vp6Tables.CoefficientBandOfIndex[index]), Vp6Tables.TokenNodeCount);
            nodes = tokens;
        }
    }

    /// <summary>Writes the token at one coded index with the range coder.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="tokens">The token probabilities of the position.</param>
    /// <param name="nodes">The first five node probabilities of the position.</param>
    /// <param name="levels">The levels by coded index.</param>
    /// <param name="index">The coded index.</param>
    /// <param name="codeType">The context from the previous token, updated.</param>
    /// <returns>The coded indexes covered, or zero at the end of the block.</returns>
    private static int WriteRangeToken(
        Vp6TestBoolStream stream,
        Vp6Model model,
        ReadOnlySpan<byte> tokens,
        ReadOnlySpan<byte> nodes,
        ReadOnlySpan<short> levels,
        int index,
        ref int codeType)
    {
        var level = levels[index];
        if (level == 0)
        {
            stream.Bool(false, nodes[0]);
            codeType = 0;
            return index == 0 ? 1 : WriteRangeRun(stream, model, nodes, levels, index);
        }

        // After a zero run the decoder knows a nonzero level follows, except at the first two indexes.
        if (index <= 1 || codeType != 0)
        {
            stream.Bool(true, nodes[0]);
        }

        codeType = WriteRangeMagnitude(stream, tokens, nodes, Math.Abs((int)level));
        stream.Flag(level < 0);
        return 1;
    }

    /// <summary>Writes the end of a block, or a run to the next nonzero level.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="nodes">The probabilities of the position.</param>
    /// <param name="levels">The levels.</param>
    /// <param name="index">The coded index of the zero, above zero.</param>
    /// <returns>The run, or zero at the end of the block.</returns>
    private static int WriteRangeRun(Vp6TestBoolStream stream, Vp6Model model, ReadOnlySpan<byte> nodes, ReadOnlySpan<short> levels, int index)
    {
        var next = levels[index..].IndexOfAnyExcept((short)0);
        stream.Bool(next >= 0, nodes[RunNode]);
        if (next < 0)
        {
            return 0;
        }

        var probabilities = model.ZeroRun.AsSpan(index >= SecondRunSetIndex ? Vp6Tables.ZeroRunNodeCount : 0, Vp6Tables.ZeroRunNodeCount);
        if (next < LongRun)
        {
            stream.Tree(Vp6Tables.ZeroRunTree, probabilities, next);
            return next;
        }

        stream.Tree(Vp6Tables.ZeroRunTree, probabilities, 0);
        for (var bit = 0; bit < LongRunBits; bit++)
        {
            stream.Bool((((next - LongRun) >> bit) & 1) != 0, probabilities[LongRunFirstNode + bit]);
        }

        return next;
    }

    /// <summary>Writes a nonzero magnitude with the range coder.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="tokens">The token probabilities.</param>
    /// <param name="nodes">The first five node probabilities.</param>
    /// <param name="magnitude">The magnitude.</param>
    /// <returns>The context for the next token.</returns>
    private static int WriteRangeMagnitude(Vp6TestBoolStream stream, ReadOnlySpan<byte> tokens, ReadOnlySpan<byte> nodes, int magnitude)
    {
        stream.Bool(magnitude > 1, nodes[LargerNode]);
        if (magnitude == 1)
        {
            return 1;
        }

        stream.Bool(magnitude > LargestPlainMagnitude, nodes[CategoryNode]);
        if (magnitude > LargestPlainMagnitude)
        {
            var token = TokenOf(magnitude);
            var category = token - FirstCategoryToken;
            stream.Tree(Vp6Tables.CategoryTree, tokens, category);
            var extra = magnitude - Vp6Tables.TokenMinimum[token];
            var probabilities = Vp6Tables.CategoryBitProbabilities.Slice(category * Vp6Tables.TokenNodeCount, Vp6Tables.TokenNodeCount);
            for (var bit = (int)Vp6Tables.CategoryTopBit[category]; bit >= 0; bit--)
            {
                stream.Bool(((extra >> bit) & 1) != 0, probabilities[bit]);
            }

            return Two;
        }

        stream.Bool(magnitude > Two, nodes[TwoNode]);
        if (magnitude > Two)
        {
            stream.Bool(magnitude > Three, tokens[ThreeOrFourNode]);
        }

        return Two;
    }

    /// <summary>Writes one block with Huffman codes.</summary>
    /// <param name="bits">The partition.</param>
    /// <param name="probe">The decoder state.</param>
    /// <param name="planeType">0 for luma, 1 for chroma.</param>
    /// <param name="levels">The levels by coded index.</param>
    /// <param name="choices">The zero-block count to write and whether an empty block codes a zero first coefficient.</param>
    private static void WriteHuffmanBlock(Vp6TestHuffmanBits bits, Vp6Stream probe, int planeType, ReadOnlySpan<short> levels, Vp6TestHuffmanChoices choices)
    {
        var model = probe.Model;
        var code = model.FirstCoefficientCodes[planeType];
        var codeType = 0;
        var index = 0;
        while (true)
        {
            var position = new Vp6HuffmanPosition(code, index, (index * Vp6Model.PlaneTypes) + planeType);
            var run = WriteHuffmanToken(bits, probe, position, levels, choices, ref codeType);
            index += run;
            if (run == 0 || index >= Vp6Tables.BlockSize)
            {
                return;
            }

            var band = Math.Min((int)Vp6Tables.CoefficientBandOfIndex[index], Vp6Tables.HuffmanBandCount - 1);
            code = model.LaterCoefficientCodes[Vp6Model.LaterCodeIndex(planeType, codeType, band)];
        }
    }

    /// <summary>Writes the token at one coded index with Huffman codes, or skips it while a zero-block count runs.</summary>
    /// <param name="bits">The partition.</param>
    /// <param name="probe">The decoder state.</param>
    /// <param name="position">The code, the coded index and its zero-block run slot.</param>
    /// <param name="levels">The levels by coded index.</param>
    /// <param name="choices">The block's free choices.</param>
    /// <param name="codeType">The context from the previous token, updated.</param>
    /// <returns>The coded indexes covered, or zero at the end of the block.</returns>
    private static int WriteHuffmanToken(
        Vp6TestHuffmanBits bits,
        Vp6Stream probe,
        Vp6HuffmanPosition position,
        ReadOnlySpan<short> levels,
        Vp6TestHuffmanChoices choices,
        ref int codeType)
    {
        var runs = probe.ZeroBlockRuns;
        if (position.Index < Vp6Stream.ZeroBlockRunIndexes && runs[position.RunSlot] > 0)
        {
            // The decoder implies a zero first coefficient, or ends the block at the second.
            runs[position.RunSlot]--;
            return position.Index == 0 ? 1 : 0;
        }

        var level = levels[position.Index];
        if (level != 0)
        {
            codeType = WriteHuffmanLevel(bits, position.Code, level);
            return 1;
        }

        return WriteHuffmanZero(bits, probe, position, levels, choices, ref codeType);
    }

    /// <summary>Writes the end of a block, or a zero token and its run or zero-block count.</summary>
    /// <param name="bits">The partition.</param>
    /// <param name="probe">The decoder state.</param>
    /// <param name="position">The code, the coded index and its zero-block run slot.</param>
    /// <param name="levels">The levels by coded index.</param>
    /// <param name="choices">The block's free choices.</param>
    /// <param name="codeType">The context from the previous token, updated.</param>
    /// <returns>The coded indexes covered, or zero at the end of the block.</returns>
    private static int WriteHuffmanZero(
        Vp6TestHuffmanBits bits,
        Vp6Stream probe,
        Vp6HuffmanPosition position,
        ReadOnlySpan<short> levels,
        Vp6TestHuffmanChoices choices,
        ref int codeType)
    {
        var index = position.Index;
        var next = levels[index..].IndexOfAnyExcept((short)0);
        if (next < 0 && (index != 0 || !choices.CodesZeroFirst))
        {
            bits.WriteCode(position.Code, Vp6Tables.EndOfBlockToken);
            if (index == 1)
            {
                probe.ZeroBlockRuns[position.RunSlot] = WriteZeroBlockRun(bits, choices.ZeroBlockRun);
            }

            return 0;
        }

        bits.WriteCode(position.Code, 0);
        codeType = 0;
        if (index != 0)
        {
            return WriteHuffmanRun(bits, probe.Model, index, next);
        }

        probe.ZeroBlockRuns[position.RunSlot] = WriteZeroBlockRun(bits, choices.ZeroBlockRun);
        return 1;
    }

    /// <summary>Writes a Huffman zero run.</summary>
    /// <param name="bits">The partition.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="index">The coded index of the zero.</param>
    /// <param name="next">The distance to the next nonzero level.</param>
    /// <returns>The run.</returns>
    private static int WriteHuffmanRun(Vp6TestHuffmanBits bits, Vp6Model model, int index, int next)
    {
        var symbol = Math.Min(next - 1, LongRun - 1);
        bits.WriteCode(model.ZeroRunCodes[index >= SecondRunSetIndex ? 1 : 0], symbol);
        if (next >= LongRun)
        {
            bits.Write(next - LongRun, LongRunBits);
        }

        return next;
    }

    /// <summary>Writes a nonzero level as a Huffman token, its extra bits and its sign.</summary>
    /// <param name="bits">The partition.</param>
    /// <param name="code">The code for the position.</param>
    /// <param name="level">The level.</param>
    /// <returns>The context for the next token.</returns>
    private static int WriteHuffmanLevel(Vp6TestHuffmanBits bits, Vp6HuffmanTree code, int level)
    {
        var magnitude = Math.Abs(level);
        var token = TokenOf(magnitude);
        bits.WriteCode(code, token);
        if (token > LargestPlainMagnitude)
        {
            bits.Write(magnitude - Vp6Tables.TokenMinimum[token], token <= LastShortCategoryToken ? token - LargestPlainMagnitude : LongestCategoryBits);
        }

        bits.Write(level < 0 ? 1 : 0, 1);
        return magnitude > 1 ? Two : 1;
    }

    /// <summary>Writes a count of following blocks that skip a token.</summary>
    /// <param name="bits">The partition.</param>
    /// <param name="count">The count, below 74.</param>
    /// <returns>The count.</returns>
    private static int WriteZeroBlockRun(Vp6TestHuffmanBits bits, int count)
    {
        if (count < MediumCount)
        {
            bits.Write(count, ShortCountBits);
        }
        else if (count < LongCount)
        {
            bits.Write(MediumCount, ShortCountBits);
            bits.Write(count - MediumCount, ShortCountBits);
        }
        else
        {
            var wide = count >= WideCount;
            bits.Write(Three, ShortCountBits);
            bits.Write(wide ? 1 : 0, 1);
            bits.Write(count - LongCount - (wide ? LargestPlainMagnitude : 0), wide ? WideCountBits : ShortCountBits);
        }

        return count;
    }

    /// <summary>Finds the token of a magnitude.</summary>
    /// <param name="magnitude">The magnitude, at least one.</param>
    /// <returns>The token, from 1 to 10.</returns>
    private static int TokenOf(int magnitude)
    {
        var token = Vp6Tables.TokenMinimum.Length - 1;
        while (Vp6Tables.TokenMinimum[token] > magnitude)
        {
            token--;
        }

        return token;
    }
}
