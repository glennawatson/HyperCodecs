// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>Predicts the samples of an intra macroblock and adds the residual to them.</summary>
[DebuggerDisplay("H264IntraReconstructor")]
internal sealed class H264IntraReconstructor
{
    /// <summary>The number of luma coefficients in a macroblock's 16 blocks.</summary>
    private const int Rows = 4;

    /// <summary>The luma blocks per two block rows, which is how far the coding order index moves down two rows.</summary>
    private const int BlocksPerBand = 8;

    /// <summary>The first scaling list of inter prediction.</summary>
    private const int InterListBase = 3;

    /// <summary>The luma blocks in a 8x8 group.</summary>
    private const int BlocksPerGroup = 4;

    /// <summary>The blocks along one side of a group.</summary>
    private const int GroupSide = 2;

    /// <summary>The picture being decoded.</summary>
    private H264Picture? _picture;

    /// <summary>The picture parameter set.</summary>
    private H264PictureParameterSet? _pictureParameterSet;

    /// <summary>The level scale factors.</summary>
    private H264LevelScale? _scale;

    /// <summary>Gets the level scale factors.</summary>
    private H264LevelScale Scale => RequiredState.Value(_scale);

    /// <summary>Gets the picture parameter set.</summary>
    private H264PictureParameterSet PictureParameterSet => RequiredState.Value(_pictureParameterSet);

    /// <summary>Gets the picture being decoded.</summary>
    private H264Picture Picture => RequiredState.Value(_picture);

    /// <summary>Points the reconstructor at a picture, so one object serves every slice of a worker.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="scale">The level scale factors.</param>
    internal void Bind(H264Picture picture, H264PictureParameterSet pictureParameterSet, H264LevelScale scale)
    {
        _picture = picture;
        _pictureParameterSet = pictureParameterSet;
        _scale = scale;
    }

    /// <summary>Makes the samples of a macroblock.</summary>
    /// <param name="macroblock">The macroblock, with its coefficients read.</param>
    /// <param name="quantizer">The macroblock's luma quantiser.</param>
    internal void Reconstruct(H264CurrentMacroblock macroblock, int quantizer)
    {
        var lumaX = macroblock.X * H264Layout.MacroblockLuma;
        var lumaY = macroblock.Y * H264Layout.MacroblockLuma;
        if (macroblock.Kind == H264MacroblockKind.Intra16x16)
        {
            ReconstructIntra16x16(macroblock, quantizer, lumaX, lumaY);
        }
        else if (macroblock.Transform8x8)
        {
            H264Luma8x8.ReconstructIntra(Picture, Scale, macroblock, quantizer);
        }
        else
        {
            ReconstructIntra4x4(macroblock, quantizer, lumaX, lumaY);
        }

        ReconstructChroma(macroblock, quantizer);
    }

    /// <summary>Adds the residual of an inter macroblock to the prediction already in the picture.</summary>
    /// <param name="macroblock">The macroblock, with its coefficients read.</param>
    /// <param name="quantizer">The macroblock's luma quantiser.</param>
    internal void AddInterResidual(H264CurrentMacroblock macroblock, int quantizer)
    {
        var stride = Picture.LumaStride;
        var x = macroblock.X * H264Layout.MacroblockLuma;
        var y = macroblock.Y * H264Layout.MacroblockLuma;
        var factors = Scale.Factors(InterListBase, quantizer % H264Layout.QuantiserPerOctave);
        for (var block = 0; block < H264Layout.LumaBlocks && !macroblock.Transform8x8; block++)
        {
            if ((macroblock.CodedBlockPatternLuma & (1 << (block / BlocksPerGroup))) == 0)
            {
                continue;
            }

            int column = H264Tables.BlockColumn[block];
            int row = H264Tables.BlockRow[block];
            var coefficients = macroblock.Luma.AsSpan(block * H264Layout.BlockSamples, H264Layout.BlockSamples);
            H264Transform.Scale4x4(coefficients, quantizer, factors, 0);
            H264Transform.AddInverse4x4(coefficients, Picture.Luma, ((y + (row * H264Layout.BlockSide)) * stride) + x + (column * H264Layout.BlockSide), stride);
        }

        if (macroblock.Transform8x8)
        {
            H264Luma8x8.AddInterResidual(Picture, Scale, macroblock, quantizer);
        }

        if (macroblock.CodedBlockPatternChroma == 0)
        {
            return;
        }

        var chromaOffset = (macroblock.Y * H264Layout.MacroblockChroma * Picture.ChromaStride) + (macroblock.X * H264Layout.MacroblockChroma);
        for (var component = 0; component < H264Layout.Components; component++)
        {
            var plane = component == 0 ? Picture.Blue : Picture.Red;
            AddChromaResidual(macroblock, component, plane, chromaOffset, ChromaQuantiserOf(quantizer, component), InterListBase);
        }
    }

    /// <summary>Finds the coding order index of the luma block at a position.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <returns>The index.</returns>
    private static int BlockIndexAt(int row, int column) =>
        ((row >> 1) * BlocksPerBand) + ((column >> 1) * BlocksPerGroup) + ((row & 1) * GroupSide) + (column & 1);

    /// <summary>Finds which neighbours of a 4x4 block hold samples that may predict it.</summary>
    /// <param name="edge">The neighbours of the macroblock.</param>
    /// <param name="block">The block, in coding order.</param>
    /// <param name="column">The block's column in the macroblock.</param>
    /// <param name="row">The block's row in the macroblock.</param>
    /// <returns>The usable neighbours.</returns>
    private static H264Neighbours BlockNeighbours(H264Neighbours edge, int block, int column, int row) =>
        new(column != 0 || edge.Left, row != 0 || edge.Top, TopRightOf(edge, block, column, row), TopLeftOf(edge, column, row));

    /// <summary>Tells whether the samples above and to the right of a block can be used.</summary>
    /// <param name="edge">The neighbours of the macroblock.</param>
    /// <param name="block">The block, in coding order.</param>
    /// <param name="column">The block's column in the macroblock.</param>
    /// <param name="row">The block's row in the macroblock.</param>
    /// <returns><see langword="true"/> when they can.</returns>
    private static bool TopRightOf(H264Neighbours edge, int block, int column, int row)
    {
        if (row == 0)
        {
            return column < H264Layout.LastBlock ? edge.Top : edge.TopRight;
        }

        return column < H264Layout.LastBlock && BlockIndexAt(row - 1, column + 1) < block;
    }

    /// <summary>Tells whether the sample above and to the left of a block can be used.</summary>
    /// <param name="edge">The neighbours of the macroblock.</param>
    /// <param name="column">The block's column in the macroblock.</param>
    /// <param name="row">The block's row in the macroblock.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    private static bool TopLeftOf(H264Neighbours edge, int column, int row)
    {
        if (column != 0 && row != 0)
        {
            return true;
        }

        if (column != 0)
        {
            return edge.Top;
        }

        return row != 0 ? edge.Left : edge.TopLeft;
    }

    /// <summary>Makes the luma samples of an Intra 16x16 macroblock.</summary>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="quantizer">The quantiser.</param>
    /// <param name="x">The first column of the macroblock.</param>
    /// <param name="y">The first row of the macroblock.</param>
    private void ReconstructIntra16x16(H264CurrentMacroblock macroblock, int quantizer, int x, int y)
    {
        var stride = Picture.LumaStride;
        var offset = (y * stride) + x;
        H264Intra16x16.Predict(Picture.Luma, offset, stride, macroblock.Intra16x16Mode, macroblock.Neighbours);
        var factors = Scale.Factors(0, quantizer % H264Layout.QuantiserPerOctave);
        H264Transform.LumaAverage(macroblock.LumaAverage, quantizer, factors[0]);
        for (var block = 0; block < H264Layout.LumaBlocks; block++)
        {
            var column = H264Tables.BlockColumn[block];
            var row = H264Tables.BlockRow[block];
            var coefficients = macroblock.Luma.AsSpan(block * H264Layout.BlockSamples, H264Layout.BlockSamples);
            coefficients[0] = macroblock.LumaAverage[(row * Rows) + column];
            H264Transform.Scale4x4(coefficients, quantizer, factors, 1);
            H264Transform.AddInverse4x4(coefficients, Picture.Luma, offset + (row * H264Layout.BlockSide * stride) + (column * H264Layout.BlockSide), stride);
        }
    }

    /// <summary>Makes the luma samples of an Intra 4x4 macroblock, one block at a time because each block predicts from the ones before it.</summary>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="quantizer">The quantiser.</param>
    /// <param name="x">The first column of the macroblock.</param>
    /// <param name="y">The first row of the macroblock.</param>
    private void ReconstructIntra4x4(H264CurrentMacroblock macroblock, int quantizer, int x, int y)
    {
        var stride = Picture.LumaStride;
        var factors = Scale.Factors(0, quantizer % H264Layout.QuantiserPerOctave);
        for (var block = 0; block < H264Layout.LumaBlocks; block++)
        {
            int column = H264Tables.BlockColumn[block];
            int row = H264Tables.BlockRow[block];
            var offset = ((y + (row * H264Layout.BlockSide)) * stride) + x + (column * H264Layout.BlockSide);
            H264Intra4x4.Predict(Picture.Luma, offset, stride, macroblock.Modes[block], BlockNeighbours(macroblock.Neighbours, block, column, row));
            if ((macroblock.CodedBlockPatternLuma & (1 << (block / BlocksPerGroup))) == 0)
            {
                continue;
            }

            var coefficients = macroblock.Luma.AsSpan(block * H264Layout.BlockSamples, H264Layout.BlockSamples);
            H264Transform.Scale4x4(coefficients, quantizer, factors, 0);
            H264Transform.AddInverse4x4(coefficients, Picture.Luma, offset, stride);
        }
    }

    /// <summary>Makes the chroma samples of the macroblock.</summary>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="quantizer">The luma quantiser.</param>
    private void ReconstructChroma(H264CurrentMacroblock macroblock, int quantizer)
    {
        var stride = Picture.ChromaStride;
        var offset = (macroblock.Y * H264Layout.MacroblockChroma * stride) + (macroblock.X * H264Layout.MacroblockChroma);
        for (var component = 0; component < H264Layout.Components; component++)
        {
            var plane = component == 0 ? Picture.Blue : Picture.Red;
            H264IntraChroma.Predict(plane, offset, stride, macroblock.ChromaMode, macroblock.Neighbours);
            if (macroblock.CodedBlockPatternChroma != 0)
            {
                AddChromaResidual(macroblock, component, plane, offset, ChromaQuantiserOf(quantizer, component), 0);
            }
        }
    }

    /// <summary>Works out the quantiser of a chroma component.</summary>
    /// <param name="quantizer">The luma quantiser.</param>
    /// <param name="component">0 for Cb, 1 for Cr.</param>
    /// <returns>The chroma quantiser.</returns>
    private int ChromaQuantiserOf(int quantizer, int component)
    {
        var shift = component == 0 ? PictureParameterSet.ChromaQuantiserOffset : PictureParameterSet.SecondChromaQuantiserOffset;
        return H264Tables.ChromaQuantiser(Math.Clamp(quantizer + shift, 0, H264Layout.QuantiserRange - 1));
    }

    /// <summary>Adds the residual of one chroma component to its prediction.</summary>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="component">0 for Cb, 1 for Cr.</param>
    /// <param name="plane">The plane.</param>
    /// <param name="offset">The index of the macroblock's first sample.</param>
    /// <param name="chromaQuantizer">The chroma quantiser.</param>
    /// <param name="listBase">The first scaling list of the kind of prediction: 0 for intra, 3 for inter.</param>
    private void AddChromaResidual(H264CurrentMacroblock macroblock, int component, byte[] plane, int offset, int chromaQuantizer, int listBase)
    {
        var stride = Picture.ChromaStride;
        var factors = Scale.Factors(listBase + 1 + component, chromaQuantizer % H264Layout.QuantiserPerOctave);
        var constantCoefficients = macroblock.ChromaAverage.AsSpan(component * H264Layout.ChromaBlocks, H264Layout.ChromaBlocks);
        H264Transform.ChromaAverage2x2(constantCoefficients, chromaQuantizer, factors[0]);
        for (var block = 0; block < H264Layout.ChromaBlocks; block++)
        {
            var coefficients = macroblock.ChromaDetail.AsSpan(((component * H264Layout.ChromaBlocks) + block) * H264Layout.BlockSamples, H264Layout.BlockSamples);
            coefficients[0] = constantCoefficients[block];
            H264Transform.Scale4x4(coefficients, chromaQuantizer, factors, 1);
            var blockOffset = offset + ((block / H264Layout.ChromaBlocksPerRow) * H264Layout.BlockSide * stride) + ((block % H264Layout.ChromaBlocksPerRow) * H264Layout.BlockSide);
            H264Transform.AddInverse4x4(coefficients, plane, blockOffset, stride);
        }
    }
}
