// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Reads the residual of a macroblock: the levels of its transform blocks (clause 7.3.5.3 of ITU-T H.264).</summary>
internal static class H264FullResidualParser
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The number of detail levels of a block of an Intra16x16 or chroma macroblock, which excludes the average level.</summary>
    private const int DetailLevelCount = 15;

    /// <summary>The number of chroma blocks of a component of 4:2:0 video.</summary>
    private const int ChromaBlocks420 = 4;

    /// <summary>The number of chroma blocks of a component of 4:2:2 video.</summary>
    private const int ChromaBlocks422 = 8;

    /// <summary>The number of 4x4 blocks in an 8x8 block.</summary>
    private const int BlocksPerBigBlock = 4;

    /// <summary>The chroma values of the coded block pattern that say detail levels follow.</summary>
    private const int ChromaWithDetail = 2;

    /// <summary>Reads the residual of the current macroblock.</summary>
    /// <param name="slice">The slice.</param>
    internal static void Parse(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        Array.Clear(macroblock.Levels);
        Array.Clear(macroblock.AverageLevels);
        Array.Clear(macroblock.ChromaAverageLevels);
        Array.Clear(macroblock.ChromaDetailLevels);
        ParseLuma(slice, 0);
        if (slice.ChromaArrayType is 1 or Twice)
        {
            ParseChroma(slice);
        }
        else if (slice.ChromaArrayType == Thrice)
        {
            ParseLuma(slice, 1);
            ParseLuma(slice, Twice);
        }
    }

    /// <summary>Reads the residual of a colour plane that is coded like luma.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    private static void ParseLuma(H264FullSlice slice, int plane)
    {
        var macroblock = slice.Macroblock;
        if (macroblock.Kind == H264FullKind.Intra16x16)
        {
            var category = H264FullCategory.ForPlane(plane, H264FullCategory.LumaAverage);
            var levels = macroblock.AverageLevels.AsSpan(plane * H264FullMacroblock.Samples4x4, H264FullMacroblock.Samples4x4);
            var count = slice.Entropy.ReadResidualBlock(slice, category, plane, 0, 0, levels);
            macroblock.AverageCoded[plane] = count > 0;
            slice.Picture.AverageFlags[macroblock.Address] |= (byte)(count > 0 ? 1 << plane : 0);
        }

        for (var quarter = 0; quarter < H264FullPicture.QuartersPerMacroblock; quarter++)
        {
            if (((macroblock.CodedBlockPatternLuma >> quarter) & 1) == 0)
            {
                continue;
            }

            if (macroblock.Transform8x8)
            {
                ParseBigBlock(slice, plane, quarter);
                continue;
            }

            for (var index = 0; index < BlocksPerBigBlock; index++)
            {
                ParseBlock(slice, plane, quarter, index);
            }
        }
    }

    /// <summary>Reads the levels of one 4x4 luma-like block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="quarter">The 8x8 block the block lies in.</param>
    /// <param name="index">The block inside the 8x8 block.</param>
    private static void ParseBlock(H264FullSlice slice, int plane, int quarter, int index)
    {
        var macroblock = slice.Macroblock;
        var x = ((quarter & 1) * H264FullTables.BigBlockSize) + ((index & 1) * H264FullTables.BlockSize);
        var y = ((quarter >> 1) * H264FullTables.BigBlockSize) + ((index >> 1) * H264FullTables.BlockSize);
        var block = ((y >> 2) * H264FullTables.BlocksAcross) + (x >> 2);
        var offset = (plane * H264FullMacroblock.PlaneSamples) + (block * H264FullMacroblock.Samples4x4);
        var isDetail = macroblock.Kind == H264FullKind.Intra16x16;
        var category = H264FullCategory.ForPlane(plane, isDetail ? H264FullCategory.LumaDetail : H264FullCategory.Luma4x4);
        var span = isDetail ? macroblock.Levels.AsSpan(offset + 1, DetailLevelCount) : macroblock.Levels.AsSpan(offset, H264FullMacroblock.Samples4x4);
        var count = slice.Entropy.ReadResidualBlock(slice, category, plane, x, y, span);
        Record(slice, plane, block, count);
    }

    /// <summary>Reads the levels of an 8x8 luma-like block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="quarter">The 8x8 block.</param>
    private static void ParseBigBlock(H264FullSlice slice, int plane, int quarter)
    {
        var macroblock = slice.Macroblock;
        var x = (quarter & 1) * H264FullTables.BigBlockSize;
        var y = (quarter >> 1) * H264FullTables.BigBlockSize;
        var offset = (plane * H264FullMacroblock.PlaneSamples) + (quarter * H264FullTables.BigBlockSamples);
        var firstBlock = ((y >> 2) * H264FullTables.BlocksAcross) + (x >> 2);
        if (slice.Entropy.IsContextAdaptiveBinaryArithmeticCoding)
        {
            var category = H264FullCategory.ForPlane(plane, H264FullCategory.Luma8x8);
            var count = slice.Entropy.ReadResidualBlock(slice, category, plane, x, y, macroblock.Levels.AsSpan(offset, H264FullTables.BigBlockSamples));
            RecordBig(slice, plane, firstBlock, count);
            return;
        }

        Span<int> levels = stackalloc int[H264FullMacroblock.Samples4x4];
        var total = 0;
        for (var index = 0; index < BlocksPerBigBlock; index++)
        {
            var blockX = x + ((index & 1) * H264FullTables.BlockSize);
            var blockY = y + ((index >> 1) * H264FullTables.BlockSize);
            var count = slice.Entropy.ReadResidualBlock(slice, H264FullCategory.ForPlane(plane, H264FullCategory.Luma4x4), plane, blockX, blockY, levels);
            for (var position = 0; position < H264FullMacroblock.Samples4x4; position++)
            {
                macroblock.Levels[offset + (BlocksPerBigBlock * position) + index] = levels[position];
            }

            var counted = (macroblock.Address * H264FullPicture.CountsPerMacroblock) + (plane * H264FullPicture.BlocksPerMacroblock);
            slice.Picture.TotalCoefficients[counted + ((blockY >> 2) * H264FullTables.BlocksAcross) + (blockX >> 2)] = (byte)count;
            total += count;
        }

        RecordBig(slice, plane, firstBlock, total);
    }

    /// <summary>Remembers what a 4x4 block carried, for the macroblocks that follow and for reconstruction.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="block">The raster index of the block.</param>
    /// <param name="count">The number of non-zero levels.</param>
    private static void Record(H264FullSlice slice, int plane, int block, int count)
    {
        var index = (slice.Macroblock.Address * H264FullPicture.CountsPerMacroblock) + (plane * H264FullPicture.BlocksPerMacroblock) + block;
        slice.Picture.TotalCoefficients[index] = (byte)count;
        slice.Picture.CodedFlags[index] = (byte)(count > 0 ? 1 : 0);
        MarkCoded(slice, plane, block, count);
    }

    /// <summary>Marks a 4x4 block as holding non-zero levels, when it does.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="block">The raster index of the block.</param>
    /// <param name="count">The number of non-zero levels.</param>
    private static void MarkCoded(H264FullSlice slice, int plane, int block, int count)
    {
        if (count == 0)
        {
            return;
        }

        var macroblock = slice.Macroblock;
        macroblock.CodedBlocks[plane] |= 1 << block;
        if (plane == 0)
        {
            slice.Picture.NonZeroBlocks[macroblock.Address] |= 1U << block;
        }
    }

    /// <summary>Remembers what an 8x8 block carried: it counts for each of its four 4x4 blocks.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="firstBlock">The raster index of the top left 4x4 block.</param>
    /// <param name="count">The number of non-zero levels.</param>
    private static void RecordBig(H264FullSlice slice, int plane, int firstBlock, int count)
    {
        var macroblock = slice.Macroblock;
        foreach (var delta in (ReadOnlySpan<int>)[0, 1, H264FullTables.BlocksAcross, H264FullTables.BlocksAcross + 1])
        {
            var index = (macroblock.Address * H264FullPicture.CountsPerMacroblock) + (plane * H264FullPicture.BlocksPerMacroblock) + firstBlock + delta;
            slice.Picture.CodedFlags[index] = (byte)(count > 0 ? 1 : 0);
            MarkCoded(slice, plane, firstBlock + delta, count);
        }
    }

    /// <summary>Reads the residual of the two chroma components of 4:2:0 or 4:2:2 video.</summary>
    /// <param name="slice">The slice.</param>
    private static void ParseChroma(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        var blocks = slice.ChromaArrayType == 1 ? ChromaBlocks420 : ChromaBlocks422;
        if (macroblock.CodedBlockPatternChroma == 0)
        {
            return;
        }

        for (var component = 0; component < H264FullMacroblock.ChromaComponents; component++)
        {
            var levels = macroblock.ChromaAverageLevels.AsSpan(component * H264FullMacroblock.ChromaBlocks, blocks);
            var count = slice.Entropy.ReadResidualBlock(slice, H264FullCategory.ChromaAverage, component + 1, 0, 0, levels);
            macroblock.ChromaAverageCoded[component] = count > 0;
            slice.Picture.AverageFlags[macroblock.Address] |= (byte)(count > 0 ? 1 << (component + 1) : 0);
        }

        if (macroblock.CodedBlockPatternChroma < ChromaWithDetail)
        {
            return;
        }

        for (var component = 0; component < H264FullMacroblock.ChromaComponents; component++)
        {
            for (var block = 0; block < blocks; block++)
            {
                ParseChromaBlock(slice, component, block);
            }
        }
    }

    /// <summary>Reads the detail levels of a chroma block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="component">0 for Cb, 1 for Cr.</param>
    /// <param name="block">The block in the 2 wide grid of chroma blocks.</param>
    private static void ParseChromaBlock(H264FullSlice slice, int component, int block)
    {
        var macroblock = slice.Macroblock;
        var x = (block & 1) * H264FullTables.BlockSize;
        var y = (block >> 1) * H264FullTables.BlockSize;
        var offset = (((component * H264FullMacroblock.ChromaBlocks) + block) * H264FullMacroblock.Samples4x4) + 1;
        var levels = macroblock.ChromaDetailLevels.AsSpan(offset, DetailLevelCount);
        var count = slice.Entropy.ReadResidualBlock(slice, H264FullCategory.ChromaDetail, component + 1, x, y, levels);
        var index = (macroblock.Address * H264FullPicture.CountsPerMacroblock) + ((component + 1) * H264FullPicture.BlocksPerMacroblock) + block;
        slice.Picture.TotalCoefficients[index] = (byte)count;
        slice.Picture.CodedFlags[index] = (byte)(count > 0 ? 1 : 0);
        macroblock.ChromaCodedBlocks[component] |= count > 0 ? 1 << block : 0;
    }
}
