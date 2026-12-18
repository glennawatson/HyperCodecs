// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Vp6;

/// <summary>Reads the Huffman coded coefficients of one macroblock (section 13.4).</summary>
/// <remarks>
/// Runs of blocks whose first coefficient is zero, or that code nothing after it, are counted once per plane type and skip
/// the token for each block in the run.
/// </remarks>
internal static class Vp6HuffmanCoefficientReader
{
    /// <summary>The zero token.</summary>
    private const int ZeroToken = 0;

    /// <summary>The largest token whose magnitude has no extra bits.</summary>
    private const int LastPlainToken = 4;

    /// <summary>The largest token whose extra bits count is its number minus four.</summary>
    private const int LastShortCategoryToken = 9;

    /// <summary>The extra bits of the largest category.</summary>
    private const int LongestCategoryBits = 11;

    /// <summary>The coded index from which the second zero-run code applies.</summary>
    private const int SecondRunSetIndex = 6;

    /// <summary>The run from which six more run bits follow.</summary>
    private const int LongRunStart = 9;

    /// <summary>The bits of a long run.</summary>
    private const int LongRunBits = 6;

    /// <summary>The bits of a short zero-block run.</summary>
    private const int ShortCountBits = 2;

    /// <summary>The short zero-block run code that adds two more bits.</summary>
    private const int MediumCount = 2;

    /// <summary>The short zero-block run code that adds a longer value.</summary>
    private const int LongCount = 3;

    /// <summary>The base of a long zero-block run.</summary>
    private const int LongCountBase = 6;

    /// <summary>The shift that turns the long run's size bit into extra bits.</summary>
    private const int LongCountSizeShift = 2;

    /// <summary>The number of coded indexes that keep a zero-block run: the first coefficient and the first later one.</summary>
    private const int RunIndexes = 2;

    /// <summary>The code type after a zero run.</summary>
    private const int AfterZero = 0;

    /// <summary>The code type after a magnitude of one.</summary>
    private const int AfterOne = 1;

    /// <summary>Reads the six blocks of one macroblock.</summary>
    /// <param name="bits">The coefficient partition.</param>
    /// <param name="stream">The stream.</param>
    /// <exception cref="InvalidDataException">The partition ran out.</exception>
    internal static void Read(ref MostSignificantBitReader bits, Vp6Stream stream)
    {
        for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
        {
            var planeType = block >= Vp6Geometry.LumaBlocks ? 1 : 0;
            var coefficients = stream.Coefficients.AsSpan(block * Vp6Tables.BlockSize, Vp6Tables.BlockSize);
            var end = ReadBlock(ref bits, stream, planeType, coefficients);
            stream.TransformChoice[block] = stream.Model.TransformChoice[Math.Min(end, Vp6Tables.BlockSize - 1)];
        }
    }

    /// <summary>Reads one block's tokens.</summary>
    /// <param name="bits">The coefficient partition.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="planeType">0 for luma, 1 for chroma.</param>
    /// <param name="coefficients">The block's coefficients.</param>
    /// <returns>The coded index after the last one read.</returns>
    private static int ReadBlock(ref MostSignificantBitReader bits, Vp6Stream stream, int planeType, Span<short> coefficients)
    {
        var model = stream.Model;
        var runs = stream.ZeroBlockRuns;
        var code = model.FirstCoefficientCodes[planeType];
        var codeType = AfterZero;
        var index = 0;
        while (true)
        {
            var run = 1;
            var runSlot = (index * Vp6Model.PlaneTypes) + planeType;
            if (index < RunIndexes && runs[runSlot] > 0)
            {
                runs[runSlot]--;
                if (index != 0)
                {
                    return index;
                }
            }
            else
            {
                run = ReadToken(ref bits, stream, new(code, index, runSlot), coefficients, ref codeType);
                if (run == 0)
                {
                    return index;
                }
            }

            index += run;
            if (index >= Vp6Tables.BlockSize)
            {
                return index;
            }

            var band = Math.Min((int)Vp6Tables.CoefficientBandOfIndex[index], Vp6Tables.HuffmanBandCount - 1);
            code = model.LaterCoefficientCodes[Vp6Model.LaterCodeIndex(planeType, codeType, band)];
        }
    }

    /// <summary>Reads one token and what follows it.</summary>
    /// <param name="bits">The coefficient partition.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="position">The code to read with, the coded index and its zero-block run slot.</param>
    /// <param name="coefficients">The block's coefficients.</param>
    /// <param name="codeType">The context for the next token, updated unless the block ends.</param>
    /// <returns>The coded indexes the token covers, or zero at the end of the block.</returns>
    /// <exception cref="InvalidDataException">The partition ran out.</exception>
    private static int ReadToken(ref MostSignificantBitReader bits, Vp6Stream stream, Vp6HuffmanPosition position, Span<short> coefficients, ref int codeType)
    {
        if (bits.BitsLeft <= 0)
        {
            throw new InvalidDataException("A VP6 Huffman coefficient partition ends before the picture does.");
        }

        var token = position.Code.Read(ref bits);
        if (token == Vp6Tables.EndOfBlockToken)
        {
            if (position.Index == 1)
            {
                stream.ZeroBlockRuns[position.RunSlot] = ReadZeroBlockRun(ref bits);
            }

            return 0;
        }

        if (token == ZeroToken)
        {
            codeType = AfterZero;
            return ReadZeroRun(ref bits, stream.Model, position.Index, stream.ZeroBlockRuns, position.RunSlot);
        }

        codeType = StoreCoefficient(ref bits, stream, token, position.Index, coefficients);
        return 1;
    }

    /// <summary>Reads a zero token's run, or the count of following blocks with a zero first coefficient.</summary>
    /// <param name="bits">The coefficient partition.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="index">The coded index.</param>
    /// <param name="runs">The zero-block runs.</param>
    /// <param name="runSlot">The zero-block run slot for the first coefficient.</param>
    /// <returns>The run of zero coefficients, at least one.</returns>
    private static int ReadZeroRun(ref MostSignificantBitReader bits, Vp6Model model, int index, int[] runs, int runSlot)
    {
        if (index == 0)
        {
            runs[runSlot] = ReadZeroBlockRun(ref bits);
            return 1;
        }

        var run = 1 + model.ZeroRunCodes[index >= SecondRunSetIndex ? 1 : 0].Read(ref bits);
        if (run >= LongRunStart)
        {
            run += (int)bits.Read(LongRunBits);
        }

        return run;
    }

    /// <summary>Reads a nonzero coefficient's magnitude and sign and stores it.</summary>
    /// <param name="bits">The coefficient partition.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="token">The token, from 1 to 10.</param>
    /// <param name="index">The coded index.</param>
    /// <param name="coefficients">The block's coefficients.</param>
    /// <returns>The context for the next token.</returns>
    private static int StoreCoefficient(ref MostSignificantBitReader bits, Vp6Stream stream, int token, int index, Span<short> coefficients)
    {
        var magnitude = (int)Vp6Tables.TokenMinimum[token];
        if (token > LastPlainToken)
        {
            magnitude += (int)bits.Read(token <= LastShortCategoryToken ? token - LastPlainToken : LongestCategoryBits);
        }

        var codeType = magnitude > 1 ? AfterOne + 1 : AfterOne;
        var value = bits.ReadBit() ? -magnitude : magnitude;
        if (index != 0)
        {
            value *= stream.LaterFactor;
        }

        coefficients[Vp6CoefficientReader.StorageIndex(stream.Model.IndexToPosition[index])] = unchecked((short)value);
        return codeType;
    }

    /// <summary>Reads how many following blocks skip a token.</summary>
    /// <param name="bits">The coefficient partition.</param>
    /// <returns>The count, below 74.</returns>
    private static int ReadZeroBlockRun(ref MostSignificantBitReader bits)
    {
        var value = (int)bits.Read(ShortCountBits);
        if (value == MediumCount)
        {
            return value + (int)bits.Read(ShortCountBits);
        }

        if (value != LongCount)
        {
            return value;
        }

        var extra = bits.ReadBit() ? 1 << LongCountSizeShift : 0;
        return LongCountBase + extra + (int)bits.Read(ShortCountBits + extra);
    }
}
