// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>What the decoder keeps about every macroblock of one coded picture (a frame or a field): what its neighbours and later pictures need.</summary>
[DebuggerDisplay("H264FullPicture: {WidthMacroblocks}x{HeightMacroblocks} macroblocks, structure {Structure}")]
internal sealed class H264FullPicture
{
    /// <summary>The 4x4 blocks in a macroblock.</summary>
    internal const int BlocksPerMacroblock = 16;

    /// <summary>The 8x8 blocks in a macroblock.</summary>
    internal const int QuartersPerMacroblock = 4;

    /// <summary>The coefficient counts kept per macroblock: 16 blocks for each of three colour planes.</summary>
    internal const int CountsPerMacroblock = 48;

    /// <summary>The motion vector components kept per macroblock for one list: two for each 4x4 block.</summary>
    internal const int VectorsPerMacroblock = 32;

    /// <summary>Gets the width of the picture in macroblocks.</summary>
    internal int WidthMacroblocks { get; private set; }

    /// <summary>Gets the height of the picture in macroblocks.</summary>
    internal int HeightMacroblocks { get; private set; }

    /// <summary>Gets the number of macroblocks.</summary>
    internal int Count => WidthMacroblocks * HeightMacroblocks;

    /// <summary>Gets or sets which part of a frame the picture is.</summary>
    internal H264FullStructure Structure { get; set; }

    /// <summary>Gets or sets a value indicating whether the picture is a frame whose macroblocks are coded in pairs that can be field or frame.</summary>
    internal bool MacroblockAdaptiveFrameField { get; set; }

    /// <summary>Gets the number of the slice each macroblock belongs to, or -1 when it was not decoded.</summary>
    internal int[] SliceNumber { get; private set; } = [];

    /// <summary>Gets the kind of each macroblock.</summary>
    internal H264FullKind[] Kind { get; private set; } = [];

    /// <summary>Gets whether each macroblock is a field macroblock.</summary>
    internal bool[] FieldMacroblock { get; private set; } = [];

    /// <summary>Gets the luma quantiser of each macroblock.</summary>
    internal sbyte[] Quantiser { get; private set; } = [];

    /// <summary>Gets whether each macroblock uses the 8x8 transform.</summary>
    internal bool[] Transform8x8 { get; private set; } = [];

    /// <summary>Gets whether each macroblock skipped the transform and quantiser (lossless coding).</summary>
    internal bool[] Bypass { get; private set; } = [];

    /// <summary>Gets the coded block pattern of each macroblock: the luma bits, then the chroma value shifted left by 4.</summary>
    internal byte[] CodedBlockPattern { get; private set; } = [];

    /// <summary>Gets the intra chroma prediction mode of each macroblock.</summary>
    internal byte[] ChromaPredictionMode { get; private set; } = [];

    /// <summary>Gets the intra prediction mode of each 4x4 block, 16 for each macroblock in raster order.</summary>
    internal sbyte[] IntraModes { get; private set; } = [];

    /// <summary>Gets the number of non-zero coefficients of each block, 48 for each macroblock: 16 for luma, then first chroma, then second chroma, in raster order.</summary>
    internal byte[] TotalCoefficients { get; private set; } = [];

    /// <summary>Gets whether each block was coded with a coded_block_flag of 1, in the layout of <see cref="TotalCoefficients"/>.</summary>
    internal byte[] CodedFlags { get; private set; } = [];

    /// <summary>Gets the coded_block_flag of the blocks of average levels of each macroblock: bit 0 luma, bit 1 first chroma, bit 2 second chroma.</summary>
    internal byte[] AverageFlags { get; private set; } = [];

    /// <summary>Gets the bits that tell, for each macroblock, which luma 4x4 blocks hold non-zero coefficients, in raster order.</summary>
    internal uint[] NonZeroBlocks { get; private set; } = [];

    /// <summary>Gets the bits that tell, for each macroblock, which 8x8 blocks were predicted directly.</summary>
    internal byte[] DirectBlocks { get; private set; } = [];

    /// <summary>Gets whether each macroblock was skipped.</summary>
    internal bool[] Skipped { get; private set; } = [];

    /// <summary>Gets the motion vectors of list 0 and list 1, two components for each 4x4 block in raster order.</summary>
    internal short[][] Vectors { get; } = [[], []];

    /// <summary>Gets the magnitudes of the motion vector differences of list 0 and list 1, in the layout of <see cref="Vectors"/>.</summary>
    internal byte[][] VectorDifferences { get; } = [[], []];

    /// <summary>Gets the reference indices of list 0 and list 1, one for each 8x8 block.</summary>
    internal sbyte[][] ReferenceIndices { get; } = [[], []];

    /// <summary>Gets the identities of the pictures list 0 and list 1 refer to, one for each 8x8 block.</summary>
    internal int[][] ReferencePictures { get; } = [[], []];

    /// <summary>Gets the slices of the picture, in the order they were decoded.</summary>
    internal List<H264FullSliceInfo> Slices { get; } = [];

    /// <summary>Gets or sets the number of macroblocks decoded so far.</summary>
    internal int Decoded { get; set; }

    /// <summary>Makes the picture ready for a new coded picture, keeping its memory when the size is the same.</summary>
    /// <param name="widthMacroblocks">The width in macroblocks.</param>
    /// <param name="heightMacroblocks">The height in macroblocks.</param>
    /// <param name="structure">Which part of a frame the picture is.</param>
    /// <param name="macroblockAdaptiveFrameField">Whether the picture is a frame of macroblock pairs.</param>
    internal void Begin(int widthMacroblocks, int heightMacroblocks, H264FullStructure structure, bool macroblockAdaptiveFrameField)
    {
        if (widthMacroblocks != WidthMacroblocks || heightMacroblocks != HeightMacroblocks)
        {
            Resize(widthMacroblocks, heightMacroblocks);
        }
        else
        {
            Clear();
        }

        Structure = structure;
        MacroblockAdaptiveFrameField = macroblockAdaptiveFrameField;
        Slices.Clear();
        Decoded = 0;
    }

    /// <summary>Allocates the arrays for a size.</summary>
    /// <param name="widthMacroblocks">The width in macroblocks.</param>
    /// <param name="heightMacroblocks">The height in macroblocks.</param>
    private void Resize(int widthMacroblocks, int heightMacroblocks)
    {
        WidthMacroblocks = widthMacroblocks;
        HeightMacroblocks = heightMacroblocks;
        var count = widthMacroblocks * heightMacroblocks;
        SliceNumber = new int[count];
        Kind = new H264FullKind[count];
        FieldMacroblock = new bool[count];
        Quantiser = new sbyte[count];
        Transform8x8 = new bool[count];
        Bypass = new bool[count];
        CodedBlockPattern = new byte[count];
        ChromaPredictionMode = new byte[count];
        IntraModes = new sbyte[count * BlocksPerMacroblock];
        TotalCoefficients = new byte[count * CountsPerMacroblock];
        CodedFlags = new byte[count * CountsPerMacroblock];
        AverageFlags = new byte[count];
        NonZeroBlocks = new uint[count];
        DirectBlocks = new byte[count];
        Skipped = new bool[count];
        for (var list = 0; list < Vectors.Length; list++)
        {
            Vectors[list] = new short[count * VectorsPerMacroblock];
            VectorDifferences[list] = new byte[count * VectorsPerMacroblock];
            ReferenceIndices[list] = new sbyte[count * QuartersPerMacroblock];
            Array.Fill(ReferenceIndices[list], (sbyte)-1);
            ReferencePictures[list] = new int[count * QuartersPerMacroblock];
        }

        Array.Fill(SliceNumber, -1);
    }

    /// <summary>Forgets everything about the macroblocks, ready to decode a picture of the same size.</summary>
    private void Clear()
    {
        Array.Fill(SliceNumber, -1);
        Array.Clear(Kind);
        Array.Clear(FieldMacroblock);
        Array.Clear(Quantiser);
        Array.Clear(Transform8x8);
        Array.Clear(Bypass);
        Array.Clear(CodedBlockPattern);
        Array.Clear(ChromaPredictionMode);
        Array.Clear(IntraModes);
        Array.Clear(TotalCoefficients);
        Array.Clear(CodedFlags);
        Array.Clear(AverageFlags);
        Array.Clear(NonZeroBlocks);
        Array.Clear(DirectBlocks);
        Array.Clear(Skipped);
        for (var list = 0; list < Vectors.Length; list++)
        {
            Array.Clear(Vectors[list]);
            Array.Clear(VectorDifferences[list]);
            Array.Fill(ReferenceIndices[list], (sbyte)-1);
            Array.Clear(ReferencePictures[list]);
        }
    }
}
