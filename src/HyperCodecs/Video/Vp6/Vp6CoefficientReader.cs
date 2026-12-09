// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Reads the range coded coefficients of one macroblock (section 13).</summary>
/// <remarks>
/// Coefficients are written in the transposed order the inverse transform reads. Later coefficients are dequantized here and
/// kept as 16-bit values that wrap, as the reference decoder keeps them; the first coefficient is dequantized after prediction.
/// </remarks>
internal static class Vp6CoefficientReader
{
    /// <summary>The coded index from which the second zero-run probability set applies.</summary>
    private const int SecondRunSetIndex = 6;

    /// <summary>The token number of the first category token.</summary>
    private const int FirstCategoryToken = 5;

    /// <summary>The smallest magnitude coded by the "three or four" branch.</summary>
    private const int ThreeOrFour = 3;

    /// <summary>The magnitude coded by the "two" branch.</summary>
    private const int Two = 2;

    /// <summary>The first-coefficient probability that chooses between three and four.</summary>
    private const int ThreeOrFourNode = 5;

    /// <summary>The node that decides between a coefficient and a run or end of block.</summary>
    private const int CoefficientNode = 0;

    /// <summary>The node that decides between a run and end of block.</summary>
    private const int RunNode = 1;

    /// <summary>The node that decides between one and larger.</summary>
    private const int LargerThanOneNode = 2;

    /// <summary>The node that decides between two to four and the categories.</summary>
    private const int CategoryNode = 3;

    /// <summary>The node that decides between two and three or four.</summary>
    private const int TwoNode = 4;

    /// <summary>The code type after a zero run.</summary>
    private const int AfterZero = 0;

    /// <summary>The code type after a magnitude of one.</summary>
    private const int AfterOne = 1;

    /// <summary>The code type after a larger magnitude.</summary>
    private const int AfterLarger = 2;

    /// <summary>The longest run coded by the run tree.</summary>
    private const int LongRunStart = 9;

    /// <summary>The bits of a long run.</summary>
    private const int LongRunBits = 6;

    /// <summary>The first run probability used for the bits of a long run.</summary>
    private const int LongRunFirstNode = 8;

    /// <summary>Reads the six blocks of one macroblock.</summary>
    /// <param name="decoder">The coefficient range decoder.</param>
    /// <param name="stream">The stream.</param>
    /// <exception cref="InvalidDataException">The partition ran out well before the picture ended.</exception>
    internal static void Read(ref Vp6RangeDecoder decoder, Vp6Stream stream)
    {
        if (decoder.IsTruncated())
        {
            throw new InvalidDataException("A VP6 coefficient partition ends before the picture does.");
        }

        var model = stream.Model;
        for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
        {
            var planeType = block >= Vp6Geometry.LumaBlocks ? 1 : 0;
            var leftSlot = Vp6Geometry.BlockLeftSlot[block];
            var aboveSlot = stream.AboveSlot[block];
            var context = stream.LeftNonZero[leftSlot] + stream.AboveNonZero[aboveSlot];
            var coefficients = stream.Coefficients.AsSpan(block * Vp6Tables.BlockSize, Vp6Tables.BlockSize);
            var end = ReadBlock(ref decoder, model, stream.LaterFactor, planeType, context, coefficients);
            var nonZero = coefficients[0] != 0 ? (byte)1 : (byte)0;
            stream.LeftNonZero[leftSlot] = nonZero;
            stream.AboveNonZero[aboveSlot] = nonZero;
            stream.TransformChoice[block] = model.TransformChoice[Math.Min(end, Vp6Tables.BlockSize - 1)];
        }
    }

    /// <summary>Gives the storage index of a zigzag position: its raster position, transposed.</summary>
    /// <param name="position">The zigzag position.</param>
    /// <returns>The storage index.</returns>
    internal static int StorageIndex(int position)
    {
        var raster = Vp6Tables.ZigzagToRaster[position];
        return (raster >> 3) | ((raster & (Vp6Geometry.BlockSize - 1)) << 3);
    }

    /// <summary>Reads one block's tokens.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="laterFactor">The later-coefficient dequantization factor.</param>
    /// <param name="planeType">0 for luma, 1 for chroma.</param>
    /// <param name="context">How many neighbours coded a nonzero first coefficient.</param>
    /// <param name="coefficients">The block's coefficients.</param>
    /// <returns>The coded index after the last one read.</returns>
    private static int ReadBlock(ref Vp6RangeDecoder decoder, Vp6Model model, int laterFactor, int planeType, int context, Span<short> coefficients)
    {
        ReadOnlySpan<byte> tokens = model.FirstCoefficient.AsSpan(planeType * Vp6Tables.TokenNodeCount, Vp6Tables.TokenNodeCount);
        ReadOnlySpan<byte> nodes = model.FirstCoefficientContext.AsSpan(
            ((planeType * Vp6Tables.PreviousValueContextCount) + context) * Vp6Tables.FirstCoefficientContextNodeCount,
            Vp6Tables.FirstCoefficientContextNodeCount);
        var codeType = AfterOne;
        var index = 0;
        while (true)
        {
            int run;
            if (CodesCoefficient(ref decoder, nodes, index, codeType))
            {
                coefficients[StorageIndex(model.IndexToPosition[index])] = ReadCoefficient(ref decoder, tokens, nodes, index != 0 ? laterFactor : 1, out codeType);
                run = 1;
            }
            else
            {
                codeType = AfterZero;
                run = index > 0 ? ReadRunOrEnd(ref decoder, model, nodes, index) : 1;
            }

            if (run == 0)
            {
                return index;
            }

            index += run;
            if (index >= Vp6Tables.BlockSize)
            {
                return index;
            }

            tokens = model.LaterCoefficient.AsSpan(Vp6Model.LaterOffset(planeType, codeType, Vp6Tables.CoefficientBandOfIndex[index]), Vp6Tables.TokenNodeCount);
            nodes = tokens;
        }
    }

    /// <summary>Decides whether a coefficient follows, which is implied after a zero run past the first later coefficient.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="nodes">The probabilities of the current position.</param>
    /// <param name="index">The coded index.</param>
    /// <param name="codeType">The context from the previous token.</param>
    /// <returns>Whether a nonzero coefficient follows.</returns>
    private static bool CodesCoefficient(ref Vp6RangeDecoder decoder, ReadOnlySpan<byte> nodes, int index, int codeType) =>
        (index > 1 && codeType == AfterZero) || decoder.Read(nodes[CoefficientNode]);

    /// <summary>Reads a nonzero coefficient and dequantizes it.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="tokens">The token probabilities.</param>
    /// <param name="nodes">The probabilities of the first five nodes.</param>
    /// <param name="factor">The dequantization factor, or 1 for the first coefficient.</param>
    /// <param name="codeType">Receives the context for the next token.</param>
    /// <returns>The coefficient, wrapped to 16 bits.</returns>
    private static short ReadCoefficient(ref Vp6RangeDecoder decoder, ReadOnlySpan<byte> tokens, ReadOnlySpan<byte> nodes, int factor, out int codeType)
    {
        var magnitude = ReadMagnitude(ref decoder, tokens, nodes, out codeType);
        var value = decoder.ReadEven() ? -magnitude : magnitude;
        return unchecked((short)(value * factor));
    }

    /// <summary>Reads whether the block ends and, if not, the run of zero coefficients.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="nodes">The probabilities of the current position.</param>
    /// <param name="index">The coded index, above zero.</param>
    /// <returns>The run, or zero at the end of the block.</returns>
    private static int ReadRunOrEnd(ref Vp6RangeDecoder decoder, Vp6Model model, ReadOnlySpan<byte> nodes, int index) =>
        decoder.Read(nodes[RunNode])
            ? ReadRun(ref decoder, model.ZeroRun.AsSpan(index >= SecondRunSetIndex ? Vp6Tables.ZeroRunNodeCount : 0, Vp6Tables.ZeroRunNodeCount))
            : 0;

    /// <summary>Reads the magnitude of a nonzero coefficient.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="tokens">The token probabilities for the category tree and the three-or-four choice.</param>
    /// <param name="nodes">The probabilities of the first five nodes.</param>
    /// <param name="codeType">Receives the context for the next token.</param>
    /// <returns>The magnitude.</returns>
    private static int ReadMagnitude(ref Vp6RangeDecoder decoder, ReadOnlySpan<byte> tokens, ReadOnlySpan<byte> nodes, out int codeType)
    {
        if (!decoder.Read(nodes[LargerThanOneNode]))
        {
            codeType = AfterOne;
            return 1;
        }

        codeType = AfterLarger;
        if (decoder.Read(nodes[CategoryNode]))
        {
            return ReadCategory(ref decoder, decoder.ReadTree(Vp6Tables.CategoryTree, tokens));
        }

        if (!decoder.Read(nodes[TwoNode]))
        {
            return Two;
        }

        return decoder.Read(tokens[ThreeOrFourNode]) ? ThreeOrFour + 1 : ThreeOrFour;
    }

    /// <summary>Reads the extra bits of a category token.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="category">The category, from 0 to 5.</param>
    /// <returns>The magnitude.</returns>
    private static int ReadCategory(ref Vp6RangeDecoder decoder, int category)
    {
        var value = (int)Vp6Tables.TokenMinimum[category + FirstCategoryToken];
        var probabilities = Vp6Tables.CategoryBitProbabilities.Slice(category * Vp6Tables.TokenNodeCount, Vp6Tables.TokenNodeCount);
        for (var bit = (int)Vp6Tables.CategoryTopBit[category]; bit >= 0; bit--)
        {
            if (decoder.Read(probabilities[bit]))
            {
                value += 1 << bit;
            }
        }

        return value;
    }

    /// <summary>Reads the length of a run of zero coefficients.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="probabilities">The fourteen run probabilities for the position.</param>
    /// <returns>The run length, at least one.</returns>
    private static int ReadRun(ref Vp6RangeDecoder decoder, ReadOnlySpan<byte> probabilities)
    {
        var run = decoder.ReadTree(Vp6Tables.ZeroRunTree, probabilities);
        if (run != 0)
        {
            return run;
        }

        run = LongRunStart;
        for (var bit = 0; bit < LongRunBits; bit++)
        {
            if (decoder.Read(probabilities[LongRunFirstNode + bit]))
            {
                run += 1 << bit;
            }
        }

        return run;
    }
}
