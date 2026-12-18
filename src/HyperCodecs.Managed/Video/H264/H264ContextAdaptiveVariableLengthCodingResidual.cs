// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads the residual blocks of a macroblock coded with CAVLC (clause 7.3.5.3 of ITU-T H.264).</summary>
internal static class H264ContextAdaptiveVariableLengthCodingResidual
{
    /// <summary>The luma blocks in an 8x8 group, which share a bit of the coded block pattern.</summary>
    private const int BlocksPerGroup = 4;

    /// <summary>The coefficients of an Intra 16x16 DC block or of a luma block.</summary>
    private const int FullBlock = 16;

    /// <summary>The coefficients of an 8x8 block.</summary>
    private const int LargeBlock = 64;

    /// <summary>The nC value of a chroma DC block.</summary>
    private const int ChromaAverageNonzeroCount = -1;

    /// <summary>The coefficients of a chroma DC block.</summary>
    private const int ChromaAverageCoefficients = 4;

    /// <summary>The coded block pattern chroma value that has AC coefficients.</summary>
    private const int ChromaWithDetail = 2;

    /// <summary>Reads the residual blocks of the macroblock.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="picture">The picture, which keeps the coefficient counts the neighbours need.</param>
    /// <param name="macroblock">The macroblock, which receives the levels.</param>
    /// <param name="slice">The number of the slice.</param>
    internal static void Read(ref MostSignificantBitReader reader, H264Picture picture, H264CurrentMacroblock macroblock, int slice)
    {
        Span<int> levels = stackalloc int[FullBlock];
        var zigzag = H264Tables.ZigZag4x4;
        var intra16 = macroblock.Kind == H264MacroblockKind.Intra16x16;
        if (intra16)
        {
            var predictedNonzeroCoefficientCount = H264Availability.LumaNonzeroCount(picture, macroblock.X, macroblock.Y, slice, 0, 0);
            _ = H264ContextAdaptiveVariableLengthCoding.Read(ref reader, predictedNonzeroCoefficientCount, FullBlock, levels);
            for (var scan = 0; scan < FullBlock; scan++)
            {
                macroblock.LumaAverage[zigzag[scan]] = levels[scan];
            }
        }

        var first = intra16 ? 1 : 0;
        var limit = intra16 ? H264Layout.DetailCoefficients : FullBlock;
        for (var block = 0; block < H264Layout.LumaBlocks; block++)
        {
            if ((macroblock.CodedBlockPatternLuma & (1 << (block / BlocksPerGroup))) == 0)
            {
                continue;
            }

            int column = H264Tables.BlockColumn[block];
            int row = H264Tables.BlockRow[block];
            var predictedNonzeroCoefficientCount = H264Availability.LumaNonzeroCount(picture, macroblock.X, macroblock.Y, slice, column, row);
            var count = H264ContextAdaptiveVariableLengthCoding.Read(ref reader, predictedNonzeroCoefficientCount, limit, levels);
            picture.Counts[(macroblock.Address * H264Picture.CountsPerMacroblock) + (row * H264Layout.BlocksPerRow) + column] = (byte)count;
            if (macroblock.Transform8x8)
            {
                // The four 4x4 reads of an 8x8 block are interleaved: read number k holds every fourth coefficient from k.
                var scan8 = H264Tables.ZigZag8x8;
                for (var scan = 0; scan < FullBlock; scan++)
                {
                    macroblock.Luma[((block / BlocksPerGroup) * LargeBlock) + scan8[(scan * BlocksPerGroup) + (block % BlocksPerGroup)]] = levels[scan];
                }

                continue;
            }

            for (var scan = 0; scan < limit; scan++)
            {
                macroblock.Luma[(block * H264Layout.BlockSamples) + zigzag[scan + first]] = levels[scan];
            }
        }

        ReadChroma(ref reader, picture, macroblock, slice, levels);
    }

    /// <summary>Reads the chroma residual: the DC levels of both components, then the AC blocks.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="picture">The picture.</param>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="levels">A place to read the levels into.</param>
    private static void ReadChroma(ref MostSignificantBitReader reader, H264Picture picture, H264CurrentMacroblock macroblock, int slice, scoped Span<int> levels)
    {
        if (macroblock.CodedBlockPatternChroma == 0)
        {
            return;
        }

        for (var component = 0; component < H264Layout.Components; component++)
        {
            _ = H264ContextAdaptiveVariableLengthCoding.Read(ref reader, ChromaAverageNonzeroCount, ChromaAverageCoefficients, levels);
            for (var index = 0; index < ChromaAverageCoefficients; index++)
            {
                macroblock.ChromaAverage[(component * ChromaAverageCoefficients) + index] = levels[index];
            }
        }

        if (macroblock.CodedBlockPatternChroma < ChromaWithDetail)
        {
            return;
        }

        ReadChromaDetail(ref reader, picture, macroblock, slice, levels);
    }

    /// <summary>Reads the chroma AC blocks.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="picture">The picture.</param>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="levels">A place to read the levels into.</param>
    private static void ReadChromaDetail(ref MostSignificantBitReader reader, H264Picture picture, H264CurrentMacroblock macroblock, int slice, scoped Span<int> levels)
    {
        var zigzag = H264Tables.ZigZag4x4;
        for (var component = 0; component < H264Layout.Components; component++)
        {
            for (var block = 0; block < H264Layout.ChromaBlocks; block++)
            {
                var predictedNonzeroCoefficientCount = H264Availability.ChromaNonzeroCount(
                    picture,
                    macroblock.X,
                    macroblock.Y,
                    slice,
                    component,
                    block % H264Layout.ChromaBlocksPerRow,
                    block / H264Layout.ChromaBlocksPerRow);
                var count = H264ContextAdaptiveVariableLengthCoding.Read(ref reader, predictedNonzeroCoefficientCount, H264Layout.DetailCoefficients, levels);
                var index = (component * H264Layout.ChromaBlocks) + block;
                picture.Counts[(macroblock.Address * H264Picture.CountsPerMacroblock) + H264Picture.ChromaCounts + index] = (byte)count;
                for (var scan = 0; scan < H264Layout.DetailCoefficients; scan++)
                {
                    macroblock.ChromaDetail[(index * H264Layout.BlockSamples) + zigzag[scan + 1]] = levels[scan];
                }
            }
        }
    }
}
