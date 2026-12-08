// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The syntax elements of the macroblock that is being decoded and the coefficients of its blocks. One instance is reused for every macroblock.</summary>
internal sealed class Mpeg4Macroblock
{
    /// <summary>Gets the dequantised coefficients of the six blocks, one after the other, each in raster order.</summary>
    internal int[] Blocks { get; } = new int[Mpeg4Constants.BlocksPerMacroblock * Mpeg4Constants.BlockLength];

    /// <summary>Gets the vectors of the two directions: the four luminance blocks of the forward direction, then those of the backward direction.</summary>
    internal Mpeg4Vector[] Vectors { get; } = new Mpeg4Vector[Mpeg4Constants.Directions * Mpeg4Constants.VectorsPerMacroblock];

    /// <summary>Gets the reference field each field of each direction predicts from: the top and bottom field of the forward direction, then those of the backward direction.</summary>
    internal byte[] FieldSelect { get; } = new byte[Mpeg4Constants.Directions * Mpeg4Constants.Fields];

    /// <summary>Gets the position of the last coefficient of each block in scan order, or -1 for a block without coefficients.</summary>
    internal int[] LastPositions { get; } = new int[Mpeg4Constants.BlocksPerMacroblock];

    /// <summary>Gets or sets a value indicating whether the macroblock is intra coded.</summary>
    internal bool IsIntra { get; set; }

    /// <summary>Gets or sets a value indicating whether the macroblock was skipped.</summary>
    internal bool IsSkipped { get; set; }

    /// <summary>Gets or sets a value indicating whether the first row or column of the coefficients of an intra block are predicted from a neighbour.</summary>
    internal bool PredictsCoefficients { get; set; }

    /// <summary>Gets or sets a value indicating whether the luminance blocks hold alternate rows of the macroblock.</summary>
    internal bool InterlacedTransform { get; set; }

    /// <summary>Gets or sets how the macroblock is predicted.</summary>
    internal Mpeg4PredictionType PredictionType { get; set; }

    /// <summary>Gets or sets a value indicating whether the macroblock is predicted forward.</summary>
    internal bool UsesForward { get; set; }

    /// <summary>Gets or sets a value indicating whether the macroblock is predicted backward.</summary>
    internal bool UsesBackward { get; set; }

    /// <summary>Gets or sets a bit for each block that has coefficients, with the first block in bit 5 as the bitstream codes it.</summary>
    internal int CodedBlocks { get; set; }

    /// <summary>Gets or sets the direction each block predicted its constant coefficient from, as a bit for each block with the first block in bit 5; set bits predict from above.</summary>
    internal int PredictionDirections { get; set; }

    /// <summary>Gets or sets the last vectors read in each direction, which the next macroblock of a bidirectional picture predicts from.</summary>
    internal Mpeg4Vector[] LastVectors { get; } = new Mpeg4Vector[Mpeg4Constants.Directions * Mpeg4Constants.Fields];

    /// <summary>Forgets the previous macroblock.</summary>
    internal void Reset()
    {
        IsIntra = false;
        IsSkipped = false;
        PredictsCoefficients = false;
        PredictionType = Mpeg4PredictionType.Frame;
        UsesForward = false;
        UsesBackward = false;
        CodedBlocks = 0;
        PredictionDirections = 0;
        Array.Clear(Blocks);
        Array.Fill(LastPositions, -1);
        Array.Clear(Vectors);
        Array.Clear(FieldSelect);
    }
}
