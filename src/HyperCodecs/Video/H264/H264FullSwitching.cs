// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>
/// Decodes the macroblocks of switching pictures: P macroblocks of SP slices and SI macroblocks (clause 8.6 of ITU-T H.264).
/// The prediction is transformed and requantised with the switching quantiser, so the picture is the same whichever pictures it was predicted from.
/// </summary>
internal static class H264FullSwitching
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The samples of a 4x4 block.</summary>
    private const int BlockSamples = 16;

    /// <summary>The number of 4x4 blocks in the chroma of a macroblock.</summary>
    private const int ChromaBlocks = 4;

    /// <summary>The columns of a 4x4 block.</summary>
    private const int Columns = 4;

    /// <summary>The highest quantiser index.</summary>
    private const int MaxQuantiser = 51;

    /// <summary>The number of quantiser steps in a doubling of the step size.</summary>
    private const int StepsPerDoubling = 6;

    /// <summary>The shift that scales the residual levels in the transform domain, by 64 in total.</summary>
    private const int LevelDrop = 6;

    /// <summary>The shift that scales the average levels of the chroma, by 2 in total.</summary>
    private const int AverageDrop = 1;

    /// <summary>The shift that brings a requantised coefficient back from the scale of the transform.</summary>
    private const int QuantiseShift = 15;

    /// <summary>The shift that brings a requantised average coefficient back from the scale of the transform.</summary>
    private const int AverageQuantiseShift = 16;

    /// <summary>The ways a coefficient position is scaled: both indices even, both odd, and the rest.</summary>
    private const int ClassCount = 3;

    /// <summary>The number of sets of scale factors, one for each remainder of the quantiser divided by 6.</summary>
    private const int Remainders = 6;

    /// <summary>Gets the normalisation factor of each position class, for each remainder of the quantiser divided by 6.</summary>
    private static ReadOnlySpan<int> Normalisation => [0x0A, 0x10, 0x0D, 0x0B, 0x12, 0x0E, 0x0D, 0x14, 0x10, 0x0E, 0x17, 0x12, 0x10, 0x19, 0x14, 0x12, 0x1D, 0x17];

    /// <summary>Gets the quantisation factor of each position class, for each remainder of the quantiser divided by 6.</summary>
    private static ReadOnlySpan<int> Quantisation => [0x3333, 0x147B, 0x1F82, 0x2E8C, 0x1234, 0x1D42, 0x2762, 0x1062, 0x199A, 0x2492, 0x0E3F, 0x16C1, 0x2000, 0x0D1B, 0x147B, 0x1C72, 0x0B4D, 0x11CF];

    /// <summary>Gets the weight each position class has when the coefficients of the prediction are combined with the levels.</summary>
    private static ReadOnlySpan<int> Weights => [0x10, 0x19, 0x14];

    /// <summary>Gets the position class of each coefficient of a 4x4 block in raster order.</summary>
    private static ReadOnlySpan<byte> PositionClass => [0, Twice, 0, Twice, Twice, 1, Twice, 1, 0, Twice, 0, Twice, Twice, 1, Twice, 1];

    /// <summary>Replaces the prediction of a luma 4x4 block in the frame with the block as the switching decoding process makes it.</summary>
    /// <param name="slice">The slice. The macroblock holds the levels of the block.</param>
    /// <param name="block">The raster index of the block in the macroblock.</param>
    internal static void Luma4x4(H264FullSlice slice, int block)
    {
        var macroblock = slice.Macroblock;
        var work = slice.Work;
        var x = (block % Columns) * Columns;
        var y = (block / Columns) * Columns;
        var coefficients = work.Block4x4;
        ReadBlock(slice, 0, x, y, coefficients);
        Forward4x4(coefficients);
        var scan = H264FullResidual.Scan4x4(slice);
        var levels = macroblock.Levels.AsSpan(block * BlockSamples, BlockSamples);
        var switching = slice.Header.Tail.SwitchingPredictedForSwitch || macroblock.Kind == H264FullKind.SwitchingIntra;
        var quantiser = macroblock.Quantiser;
        var switchQuantiser = slice.SwitchingQuantiser;
        for (var position = 0; position < BlockSamples; position++)
        {
            var raster = scan[position];
            coefficients[raster] = Combine(coefficients[raster], levels[position], raster, quantiser, switchQuantiser, switching);
        }

        Finish(slice, 0, x, y, coefficients, switchQuantiser, 0);
    }

    /// <summary>Replaces the prediction of the chroma of the macroblock in the frame with the chroma as the switching decoding process makes it.</summary>
    /// <param name="slice">The slice. The macroblock holds the levels of the chroma.</param>
    internal static void Chroma(H264FullSlice slice)
    {
        for (var component = 0; component < H264FullMacroblock.ChromaComponents; component++)
        {
            ChromaComponent(slice, component);
        }
    }

    /// <summary>Gets the quantiser of a chroma component that goes with a luma quantiser.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="component">0 for first chroma, 1 for second chroma.</param>
    /// <param name="luma">The luma quantiser.</param>
    /// <returns>The chroma quantiser.</returns>
    private static int ChromaQuantiser(H264FullSlice slice, int component, int luma)
    {
        var offset = component == 0 ? slice.PictureParameterSet.ChromaQuantiserOffset : slice.PictureParameterSet.SecondChromaQuantiserOffset;
        var index = Math.Clamp(luma + offset, 0, MaxQuantiser);
        return H264Tables.ChromaQuantiser(index);
    }

    /// <summary>Switching-decodes one chroma component.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="component">0 for first chroma, 1 for second chroma.</param>
    private static void ChromaComponent(H264FullSlice slice, int component)
    {
        var macroblock = slice.Macroblock;
        var work = slice.Work;
        var plane = component + 1;
        var switching = slice.Header.Tail.SwitchingPredictedForSwitch || macroblock.Kind == H264FullKind.SwitchingIntra;
        var quantiser = ChromaQuantiser(slice, component, macroblock.Quantiser);
        var switchQuantiser = ChromaQuantiser(slice, component, slice.SwitchingQuantiser);
        var scan = H264FullResidual.Scan4x4(slice);
        var blocks = work.Plane;
        for (var block = 0; block < ChromaBlocks; block++)
        {
            var coefficients = blocks.AsSpan(block * BlockSamples, BlockSamples);
            ReadBlock(slice, plane, (block & 1) * Columns, (block >> 1) * Columns, coefficients);
            Forward4x4(coefficients);
            var levels = macroblock.ChromaDetailLevels.AsSpan(((component * H264FullMacroblock.ChromaBlocks) + block) * BlockSamples, BlockSamples);
            for (var position = 1; position < BlockSamples; position++)
            {
                var raster = scan[position];
                coefficients[raster] = Combine(coefficients[raster], levels[position], raster, quantiser, switchQuantiser, switching);
            }
        }

        var averages = work.Averages;
        var averageLevels = macroblock.ChromaAverageLevels.AsSpan(component * H264FullMacroblock.ChromaBlocks, ChromaBlocks);
        Hadamard(blocks, averages);
        for (var index = 0; index < ChromaBlocks; index++)
        {
            averages[index] = CombineAverage(averages[index], averageLevels[index], quantiser, switchQuantiser, switching);
        }

        HadamardInPlace(averages);
        var step = Normalisation[((switchQuantiser % Remainders) * ClassCount)];
        for (var block = 0; block < ChromaBlocks; block++)
        {
            var coefficients = blocks.AsSpan(block * BlockSamples, BlockSamples);
            coefficients[0] = ((averages[block] * step) << (switchQuantiser / StepsPerDoubling)) >> AverageDrop;
            Finish(slice, plane, (block & 1) * Columns, (block >> 1) * Columns, coefficients, switchQuantiser, 1);
        }
    }

    /// <summary>Combines a coefficient of the prediction with a level of the residual.</summary>
    /// <param name="predicted">The coefficient of the transformed prediction.</param>
    /// <param name="level">The level of the residual.</param>
    /// <param name="raster">The position of the coefficient in the block.</param>
    /// <param name="quantiser">The quantiser of the macroblock.</param>
    /// <param name="switchQuantiser">The switching quantiser.</param>
    /// <param name="switching">Whether the picture is decoded as a switching picture, which adds the level after requantising the prediction.</param>
    /// <returns>The quantised coefficient of the decoded block.</returns>
    private static int Combine(int predicted, int level, int raster, int quantiser, int switchQuantiser, bool switching)
    {
        var positionClass = PositionClass[raster];
        if (switching)
        {
            return level + Requantise(predicted, positionClass, switchQuantiser, QuantiseShift);
        }

        var scale = Normalisation[((quantiser % Remainders) * ClassCount) + positionClass] * Weights[positionClass];
        var sum = predicted + (((level * scale) << (quantiser / StepsPerDoubling)) >> LevelDrop);
        return Requantise(sum, positionClass, switchQuantiser, QuantiseShift);
    }

    /// <summary>Combines an average coefficient of the prediction with an average level of the residual.</summary>
    /// <param name="predicted">The average coefficient of the transformed prediction.</param>
    /// <param name="level">The average level of the residual.</param>
    /// <param name="quantiser">The quantiser of the macroblock.</param>
    /// <param name="switchQuantiser">The switching quantiser.</param>
    /// <param name="switching">Whether the picture is decoded as a switching picture.</param>
    /// <returns>The quantised average coefficient of the decoded block.</returns>
    private static int CombineAverage(int predicted, int level, int quantiser, int switchQuantiser, bool switching)
    {
        if (switching)
        {
            return level + Requantise(predicted, 0, switchQuantiser, AverageQuantiseShift);
        }

        var step = Normalisation[(quantiser % Remainders) * ClassCount];
        var sum = predicted + (((level * step) << (quantiser / StepsPerDoubling)) >> AverageDrop);
        return Requantise(sum, 0, switchQuantiser, AverageQuantiseShift);
    }

    /// <summary>Quantises a coefficient with the switching quantiser.</summary>
    /// <param name="value">The coefficient.</param>
    /// <param name="positionClass">The position class of the coefficient.</param>
    /// <param name="switchQuantiser">The switching quantiser.</param>
    /// <param name="shift">The shift that brings the product back to the scale of a level: 15, or 16 for the average coefficients of chroma.</param>
    /// <returns>The quantised value.</returns>
    private static int Requantise(int value, int positionClass, int switchQuantiser, int shift)
    {
        var scale = Quantisation[((switchQuantiser % Remainders) * ClassCount) + positionClass];
        var total = shift + (switchQuantiser / StepsPerDoubling);
        var magnitude = (int)((((long)Math.Abs(value) * scale) + (1L << (total - 1))) >> total);
        return value < 0 ? -magnitude : magnitude;
    }

    /// <summary>Scales a block's quantised coefficients, transforms them back and writes the samples over the prediction.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="x">The column of the block in the macroblock.</param>
    /// <param name="y">The row of the block in the macroblock.</param>
    /// <param name="coefficients">The quantised coefficients in raster order.</param>
    /// <param name="switchQuantiser">The switching quantiser.</param>
    /// <param name="first">The first coefficient to scale; 1 when the average coefficient is scaled already.</param>
    private static void Finish(H264FullSlice slice, int plane, int x, int y, Span<int> coefficients, int switchQuantiser, int first)
    {
        H264FullTransform.Scale4x4(coefficients, switchQuantiser, slice.Scale.For4x4(0, switchQuantiser % H264FullScale.QuantiserCycle), first);
        H264FullTransform.Inverse4x4(coefficients);
        var geometry = H264FullNeighbours.GeometryOf(slice, plane, slice.Macroblock.Address);
        var samples = slice.Frame.Plane(plane);
        var maximum = slice.MaxSample(plane);
        for (var row = 0; row < Columns; row++)
        {
            var origin = geometry.Base + ((y + row) * geometry.Step) + x;
            for (var column = 0; column < Columns; column++)
            {
                samples[origin + column] = (ushort)Math.Clamp(coefficients[(row * Columns) + column], 0, maximum);
            }
        }
    }

    /// <summary>Reads a 4x4 block of prediction samples from the frame.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="x">The column of the block in the macroblock.</param>
    /// <param name="y">The row of the block in the macroblock.</param>
    /// <param name="block">Receives the 16 samples in raster order.</param>
    private static void ReadBlock(H264FullSlice slice, int plane, int x, int y, Span<int> block)
    {
        var geometry = H264FullNeighbours.GeometryOf(slice, plane, slice.Macroblock.Address);
        var samples = slice.Frame.Plane(plane);
        for (var row = 0; row < Columns; row++)
        {
            var origin = geometry.Base + ((y + row) * geometry.Step) + x;
            for (var column = 0; column < Columns; column++)
            {
                block[(row * Columns) + column] = samples[origin + column];
            }
        }
    }

    /// <summary>Applies the forward 4x4 integer transform to a block in place.</summary>
    /// <param name="block">The 16 samples in raster order, replaced by the coefficients.</param>
    private static void Forward4x4(Span<int> block)
    {
        for (var row = 0; row < Columns; row++)
        {
            Forward4(block, row * Columns, 1);
        }

        for (var column = 0; column < Columns; column++)
        {
            Forward4(block, column, Columns);
        }
    }

    /// <summary>Applies the forward 4-point transform to four values.</summary>
    /// <param name="values">The values.</param>
    /// <param name="start">The index of the first value.</param>
    /// <param name="step">The distance between values.</param>
    private static void Forward4(Span<int> values, int start, int step)
    {
        var a = values[start];
        var b = values[start + step];
        var c = values[start + (Twice * step)];
        var d = values[start + (Thrice * step)];
        var sum03 = a + d;
        var sum12 = b + c;
        var difference12 = b - c;
        var difference03 = a - d;
        values[start] = sum03 + sum12;
        values[start + step] = (Twice * difference03) + difference12;
        values[start + (Twice * step)] = sum03 - sum12;
        values[start + (Thrice * step)] = difference03 - (Twice * difference12);
    }

    /// <summary>Applies the 2x2 transform to the average coefficients of the four chroma blocks of the prediction.</summary>
    /// <param name="blocks">The four blocks of 16 coefficients.</param>
    /// <param name="result">Receives the four transformed values.</param>
    private static void Hadamard(ReadOnlySpan<int> blocks, Span<int> result)
    {
        result[0] = blocks[0];
        result[1] = blocks[BlockSamples];
        result[2] = blocks[Twice * BlockSamples];
        result[3] = blocks[Thrice * BlockSamples];
        HadamardInPlace(result);
    }

    /// <summary>Applies the 2x2 transform to four values in place.</summary>
    /// <param name="values">The four values in raster order.</param>
    private static void HadamardInPlace(Span<int> values)
    {
        var a = values[0];
        var b = values[1];
        var c = values[2];
        var d = values[3];
        values[0] = a + b + c + d;
        values[1] = a - b + c - d;
        values[2] = a + b - c - d;
        values[3] = a - b - c + d;
    }
}
