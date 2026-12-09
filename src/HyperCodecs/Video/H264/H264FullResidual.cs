// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Turns the levels of a macroblock into residual samples and adds them to the prediction already in the frame (clause 8.5 of ITU-T H.264).</summary>
internal static class H264FullResidual
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The count four: a weight, a shift or a distance of four, such as the width of a 4x4 block.</summary>
    private const int Fourfold = 4;

    /// <summary>The count eight: the width of an 8x8 block or a shift of eight.</summary>
    private const int Eightfold = 8;

    /// <summary>The first quantiser value whose chroma quantiser differs from the luma one.</summary>
    private const int ChromaQuantiserKnee = 30;

    /// <summary>The highest quantiser value.</summary>
    private const int MaxQuantiser = 51;

    /// <summary>The number of luma-like 4x4 block rows and columns in a macroblock.</summary>
    private const int BlocksAcross = H264FullTables.BlocksAcross;

    /// <summary>Gets the quantiser parameter of a colour plane for a luma quantiser.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="luma">The luma quantiser of the macroblock, without the offset of the bit depth.</param>
    /// <returns>The quantiser parameter to scale levels with, including the offset of the bit depth.</returns>
    internal static int QuantiserOf(H264FullSlice slice, int plane, int luma)
    {
        if (plane == 0 || slice.SequenceParameterSet.SeparateColourPlanes)
        {
            return luma + slice.SequenceParameterSet.QuantiserBitDepthOffsetLuma;
        }

        var offset = plane == 1 ? slice.PictureParameterSet.ChromaQuantiserOffset : slice.PictureParameterSet.SecondChromaQuantiserOffset;
        var index = Math.Clamp(luma + offset, -slice.SequenceParameterSet.QuantiserBitDepthOffsetChroma, MaxQuantiser);
        var chroma = index < ChromaQuantiserKnee ? index : H264Tables.ChromaQuantiser(index);
        return chroma + slice.SequenceParameterSet.QuantiserBitDepthOffsetChroma;
    }

    /// <summary>Gets the scan that maps the position of a level to its place in a 4x4 block.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The raster index of each position.</returns>
    internal static ReadOnlySpan<byte> Scan4x4(H264FullSlice slice) => slice.FieldPicture || slice.Macroblock.Field ? H264FullTables.FieldScan4x4 : H264Tables.ZigZag4x4;

    /// <summary>Gets the scan that maps the position of a level to its place in an 8x8 block.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The raster index of each position.</returns>
    internal static ReadOnlySpan<byte> Scan8x8(H264FullSlice slice) => slice.FieldPicture || slice.Macroblock.Field ? H264FullTables.FieldScan8x8 : H264Tables.ZigZag8x8;

    /// <summary>Adds the residual of the 4x4 blocks of a luma-like plane of a macroblock that is not predicted block by block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    internal static void AddPlane(H264FullSlice slice, int plane)
    {
        var macroblock = slice.Macroblock;
        if (macroblock.Kind == H264FullKind.Intra16x16)
        {
            AddIntra16x16(slice, plane);
            return;
        }

        if (macroblock.CodedBlockPatternLuma == 0)
        {
            return;
        }

        if (macroblock.Transform8x8)
        {
            for (var quarter = 0; quarter < H264FullPicture.QuartersPerMacroblock; quarter++)
            {
                if (((macroblock.CodedBlockPatternLuma >> quarter) & 1) != 0 && Residual8x8(slice, plane, quarter, slice.Work.Block8x8))
                {
                    AddBlock(slice, plane, (quarter & 1) * H264FullTables.BigBlockSize, (quarter >> 1) * H264FullTables.BigBlockSize, H264FullTables.BigBlockSize, slice.Work.Block8x8);
                }
            }

            return;
        }

        for (var block = 0; block < H264FullPicture.BlocksPerMacroblock; block++)
        {
            if (((macroblock.CodedBlocks[plane] >> block) & 1) == 0)
            {
                continue;
            }

            Residual4x4(slice, plane, block, 0, false, slice.Work.Block4x4);
            AddBlock(slice, plane, (block % BlocksAcross) * H264FullTables.BlockSize, (block / BlocksAcross) * H264FullTables.BlockSize, H264FullTables.BlockSize, slice.Work.Block4x4);
        }
    }

    /// <summary>Adds the residual of one 4x4 block of an Intra4x4 macroblock, then applies the lossless prediction when the macroblock skips the transform.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="block">The raster index of the block.</param>
    /// <param name="mode">The prediction mode of the block.</param>
    internal static void AddIntraBlock4x4(H264FullSlice slice, int plane, int block, int mode)
    {
        if (((slice.Macroblock.CodedBlocks[plane] >> block) & 1) == 0)
        {
            return;
        }

        Residual4x4(slice, plane, block, 0, false, slice.Work.Block4x4);
        if (slice.Macroblock.Bypass && mode <= H264FullIntraPredictor.Horizontal)
        {
            Accumulate(slice.Work.Block4x4, H264FullTables.BlockSize, H264FullTables.BlockSize, mode == H264FullIntraPredictor.Horizontal);
        }

        AddBlock(slice, plane, (block % BlocksAcross) * H264FullTables.BlockSize, (block / BlocksAcross) * H264FullTables.BlockSize, H264FullTables.BlockSize, slice.Work.Block4x4);
    }

    /// <summary>Adds the residual of one 8x8 block of an Intra8x8 macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="quarter">The 8x8 block.</param>
    /// <param name="mode">The prediction mode of the block.</param>
    internal static void AddIntraBlock8x8(H264FullSlice slice, int plane, int quarter, int mode)
    {
        if (((slice.Macroblock.CodedBlockPatternLuma >> quarter) & 1) == 0 || !Residual8x8(slice, plane, quarter, slice.Work.Block8x8))
        {
            return;
        }

        if (slice.Macroblock.Bypass && mode <= H264FullIntraPredictor.Horizontal)
        {
            Accumulate(slice.Work.Block8x8, H264FullTables.BigBlockSize, H264FullTables.BigBlockSize, mode == H264FullIntraPredictor.Horizontal);
        }

        AddBlock(slice, plane, (quarter & 1) * H264FullTables.BigBlockSize, (quarter >> 1) * H264FullTables.BigBlockSize, H264FullTables.BigBlockSize, slice.Work.Block8x8);
    }

    /// <summary>Adds the residual of the chroma of a macroblock with subsampled chroma.</summary>
    /// <param name="slice">The slice.</param>
    internal static void AddChroma(H264FullSlice slice)
    {
        if (slice.Macroblock.CodedBlockPatternChroma == 0)
        {
            return;
        }

        for (var component = 0; component < H264FullMacroblock.ChromaComponents; component++)
        {
            AddChromaComponent(slice, component);
        }
    }

    /// <summary>Works out the residual of a 4x4 block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="block">The raster index of the block.</param>
    /// <param name="average">The average level of the block when it was transformed with the others, otherwise ignored.</param>
    /// <param name="hasAverage">Whether the block's average level was coded apart from its other levels.</param>
    /// <param name="result">Receives the 16 residual samples in raster order.</param>
    internal static void Residual4x4(H264FullSlice slice, int plane, int block, int average, bool hasAverage, Span<int> result)
    {
        var macroblock = slice.Macroblock;
        result.Clear();
        var scan = Scan4x4(slice);
        var levels = macroblock.Levels.AsSpan((plane * H264FullMacroblock.PlaneSamples) + (block * H264FullMacroblock.Samples4x4), H264FullMacroblock.Samples4x4);
        for (var position = hasAverage ? 1 : 0; position < H264FullMacroblock.Samples4x4; position++)
        {
            result[scan[position]] = levels[position];
        }

        if (hasAverage)
        {
            result[0] = average;
        }

        if (macroblock.Bypass)
        {
            return;
        }

        var quantiser = QuantiserOf(slice, plane, macroblock.Quantiser);
        var scale = slice.Scale.For4x4(ListOf(slice, plane, false), quantiser % H264FullScale.QuantiserCycle);
        H264FullTransform.Scale4x4(result, quantiser, scale, hasAverage ? 1 : 0);
        H264FullTransform.Inverse4x4(result);
    }

    /// <summary>Works out the residual of an 8x8 block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="quarter">The 8x8 block.</param>
    /// <param name="result">Receives the 64 residual samples in raster order.</param>
    /// <returns>Whether the block has any residual.</returns>
    internal static bool Residual8x8(H264FullSlice slice, int plane, int quarter, Span<int> result)
    {
        var macroblock = slice.Macroblock;
        result.Clear();
        var scan = Scan8x8(slice);
        var levels = macroblock.Levels.AsSpan((plane * H264FullMacroblock.PlaneSamples) + (quarter * H264FullTables.BigBlockSamples), H264FullTables.BigBlockSamples);
        var any = false;
        for (var position = 0; position < H264FullTables.BigBlockSamples; position++)
        {
            result[scan[position]] = levels[position];
            any |= levels[position] != 0;
        }

        if (!any)
        {
            return false;
        }

        if (!macroblock.Bypass)
        {
            var quantiser = QuantiserOf(slice, plane, macroblock.Quantiser);
            var scale = slice.Scale.For8x8(ListOf(slice, plane, true), quantiser % H264FullScale.QuantiserCycle);
            H264FullTransform.Scale8x8(result, quantiser, scale);
            H264FullTransform.Inverse8x8(result);
        }

        return true;
    }

    /// <summary>Adds residual samples to the prediction in the frame, clipping to the range of the samples.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="x">The column of the block in the macroblock's plane.</param>
    /// <param name="y">The row of the block in the macroblock's plane.</param>
    /// <param name="size">The width and height of the block.</param>
    /// <param name="residual">The residual samples in raster order.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void AddBlock(H264FullSlice slice, int plane, int x, int y, int size, ReadOnlySpan<int> residual) =>
        AddRectangle(slice, plane, x, y, size, size, residual);

    /// <summary>Adds residual samples to the prediction in the frame.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="x">The column of the rectangle.</param>
    /// <param name="y">The row of the rectangle.</param>
    /// <param name="width">The width of the rectangle.</param>
    /// <param name="height">The height of the rectangle.</param>
    /// <param name="residual">The residual samples in raster order.</param>
    internal static void AddRectangle(H264FullSlice slice, int plane, int x, int y, int width, int height, ReadOnlySpan<int> residual)
    {
        var geometry = H264FullNeighbours.GeometryOf(slice, plane, slice.Macroblock.Address);
        var samples = slice.Frame.Plane(H264FullNeighbours.FramePlane(slice, plane));
        var maximum = slice.MaxSample(plane);
        for (var row = 0; row < height; row++)
        {
            var origin = geometry.Base + ((y + row) * geometry.Step) + x;
            for (var column = 0; column < width; column++)
            {
                samples[origin + column] = (ushort)Math.Clamp(samples[origin + column] + residual[(row * width) + column], 0, maximum);
            }
        }
    }

    /// <summary>Gets the index of the scaling list a colour plane uses.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="eight">Whether the list is for 8x8 blocks.</param>
    /// <returns>The index.</returns>
    private static int ListOf(H264FullSlice slice, int plane, bool eight)
    {
        var colour = slice.SequenceParameterSet.SeparateColourPlanes ? slice.ColourPlane : plane;
        var inter = slice.Macroblock.Kind.IsInter() ? 1 : 0;
        return eight ? (colour * Twice) + inter : (inter * Thrice) + colour;
    }

    /// <summary>Adds the residual of an Intra16x16 macroblock for a luma-like plane.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    private static void AddIntra16x16(H264FullSlice slice, int plane)
    {
        var macroblock = slice.Macroblock;
        var work = slice.Work;
        var averages = work.Averages;
        var scan = Scan4x4(slice);
        averages.AsSpan().Clear();
        var levels = macroblock.AverageLevels.AsSpan(plane * H264FullMacroblock.Samples4x4, H264FullMacroblock.Samples4x4);
        for (var position = 0; position < H264FullMacroblock.Samples4x4; position++)
        {
            averages[scan[position]] = levels[position];
        }

        if (!macroblock.Bypass)
        {
            var quantiser = QuantiserOf(slice, plane, macroblock.Quantiser);
            H264FullTransform.LumaAverage(averages, quantiser, slice.Scale.For4x4(ListOf(slice, plane, false), quantiser % H264FullScale.QuantiserCycle)[0]);
        }

        var whole = work.Plane;
        whole.AsSpan().Clear();
        for (var block = 0; block < H264FullPicture.BlocksPerMacroblock; block++)
        {
            var hasLevels = ((macroblock.CodedBlocks[plane] >> block) & 1) != 0;
            if (!hasLevels && averages[block] == 0)
            {
                continue;
            }

            Residual4x4(slice, plane, block, averages[block], true, work.Block4x4);
            Place(whole, work.Block4x4, (block % BlocksAcross) * H264FullTables.BlockSize, (block / BlocksAcross) * H264FullTables.BlockSize, H264FullTables.BlockSize, H264FullTables.MacroblockSize);
        }

        if (macroblock.Bypass && macroblock.Intra16x16Mode <= H264FullIntraPredictor.Horizontal16x16)
        {
            Accumulate(whole, H264FullTables.MacroblockSize, H264FullTables.MacroblockSize, macroblock.Intra16x16Mode == H264FullIntraPredictor.Horizontal16x16);
        }

        AddRectangle(slice, plane, 0, 0, H264FullTables.MacroblockSize, H264FullTables.MacroblockSize, whole);
    }

    /// <summary>Adds the residual of one chroma component.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="component">0 for first chroma, 1 for second chroma.</param>
    private static void AddChromaComponent(H264FullSlice slice, int component)
    {
        var macroblock = slice.Macroblock;
        var work = slice.Work;
        var plane = component + 1;
        var blocks = slice.ChromaArrayType == 1 ? Fourfold : Eightfold;
        var width = slice.ChromaMacroblockWidth;
        var height = slice.ChromaMacroblockHeight;
        var averages = work.Averages;
        averages.AsSpan().Clear();
        PrepareChromaAverages(slice, component, blocks, averages);
        var whole = work.Plane;
        whole.AsSpan(0, width * height).Clear();
        for (var block = 0; block < blocks; block++)
        {
            var hasLevels = ((macroblock.ChromaCodedBlocks[component] >> block) & 1) != 0;
            if (!hasLevels && averages[block] == 0)
            {
                continue;
            }

            ChromaResidual(slice, component, block, averages[block], work.Block4x4);
            Place(whole, work.Block4x4, (block & 1) * H264FullTables.BlockSize, (block >> 1) * H264FullTables.BlockSize, H264FullTables.BlockSize, width);
        }

        if (macroblock.Bypass && macroblock.ChromaMode is H264FullIntraPredictor.HorizontalChroma or H264FullIntraPredictor.VerticalChroma && macroblock.Kind.IsIntra())
        {
            Accumulate(whole.AsSpan(0, width * height), width, height, macroblock.ChromaMode == H264FullIntraPredictor.HorizontalChroma);
        }

        AddRectangle(slice, plane, 0, 0, width, height, whole);
    }

    /// <summary>Transforms and scales the average levels of the chroma blocks of a component.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="component">0 for first chroma, 1 for second chroma.</param>
    /// <param name="blocks">The number of chroma blocks.</param>
    /// <param name="averages">Receives the average level of each block.</param>
    private static void PrepareChromaAverages(H264FullSlice slice, int component, int blocks, Span<int> averages)
    {
        var macroblock = slice.Macroblock;
        var levels = macroblock.ChromaAverageLevels.AsSpan(component * H264FullMacroblock.ChromaBlocks, blocks);
        if (slice.ChromaArrayType == 1)
        {
            levels.CopyTo(averages);
        }
        else
        {
            for (var index = 0; index < blocks; index++)
            {
                averages[index] = levels[H264FullTables.Chroma422Scan[index]];
            }
        }

        if (macroblock.Bypass)
        {
            return;
        }

        var plane = component + 1;
        var quantiser = QuantiserOf(slice, plane, macroblock.Quantiser);
        if (slice.ChromaArrayType == 1)
        {
            H264FullTransform.ChromaAverage420(averages[..blocks], quantiser, slice.Scale.For4x4(ListOf(slice, plane, false), quantiser % H264FullScale.QuantiserCycle)[0]);
            return;
        }

        var average = quantiser + H264FullTables.Chroma422QuantiserOffset;
        H264FullTransform.ChromaAverage422(averages[..blocks], average, slice.Scale.For4x4(ListOf(slice, plane, false), average % H264FullScale.QuantiserCycle)[0]);
    }

    /// <summary>Works out the residual of a chroma block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="component">0 for first chroma, 1 for second chroma.</param>
    /// <param name="block">The block in the grid of chroma blocks.</param>
    /// <param name="average">The block's average level after its transform.</param>
    /// <param name="result">Receives the 16 residual samples.</param>
    private static void ChromaResidual(H264FullSlice slice, int component, int block, int average, Span<int> result)
    {
        var macroblock = slice.Macroblock;
        result.Clear();
        var scan = Scan4x4(slice);
        var levels = macroblock.ChromaDetailLevels.AsSpan((((component * H264FullMacroblock.ChromaBlocks) + block) * H264FullMacroblock.Samples4x4), H264FullMacroblock.Samples4x4);
        for (var position = 1; position < H264FullMacroblock.Samples4x4; position++)
        {
            result[scan[position]] = levels[position];
        }

        result[0] = average;
        if (macroblock.Bypass)
        {
            return;
        }

        var plane = component + 1;
        var quantiser = QuantiserOf(slice, plane, macroblock.Quantiser);
        H264FullTransform.Scale4x4(result, quantiser, slice.Scale.For4x4(ListOf(slice, plane, false), quantiser % H264FullScale.QuantiserCycle), 1);
        H264FullTransform.Inverse4x4(result);
    }

    /// <summary>Copies a block into a larger array of samples.</summary>
    /// <param name="target">The array.</param>
    /// <param name="block">The block, 4 samples wide.</param>
    /// <param name="x">The column of the block in the array.</param>
    /// <param name="y">The row of the block in the array.</param>
    /// <param name="size">The width of the block.</param>
    /// <param name="stride">The width of the array.</param>
    private static void Place(Span<int> target, ReadOnlySpan<int> block, int x, int y, int size, int stride)
    {
        for (var row = 0; row < size; row++)
        {
            block.Slice(row * size, size).CopyTo(target[(((y + row) * stride) + x)..]);
        }
    }

    /// <summary>Adds up the samples of a residual block along rows or down columns, as the lossless prediction does (clause 8.5.14).</summary>
    /// <param name="residual">The residual samples in raster order.</param>
    /// <param name="width">The width of the block.</param>
    /// <param name="height">The height of the block.</param>
    /// <param name="horizontal">Whether to add along each row, otherwise down each column.</param>
    private static void Accumulate(Span<int> residual, int width, int height, bool horizontal)
    {
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                if (horizontal && column > 0)
                {
                    residual[(row * width) + column] += residual[(row * width) + column - 1];
                }
                else if (!horizontal && row > 0)
                {
                    residual[(row * width) + column] += residual[((row - 1) * width) + column];
                }
            }
        }
    }
}
