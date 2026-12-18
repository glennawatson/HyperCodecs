// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>The macroblock being decoded: where it is, how it is coded and the residual it carries.</summary>
[DebuggerDisplay("H264FullMacroblock: address {Address}, kind {Kind}")]
internal sealed class H264FullMacroblock
{
    /// <summary>The samples of a 4x4 block.</summary>
    internal const int Samples4x4 = 16;

    /// <summary>The samples of one colour plane of a macroblock.</summary>
    internal const int PlaneSamples = 256;

    /// <summary>The chroma blocks of 4:2:2 video, which is the most a colour has that is not coded like luma.</summary>
    internal const int ChromaBlocks = 8;

    /// <summary>The number of chroma components: first chroma and second chroma.</summary>
    internal const int ChromaComponents = 2;

    /// <summary>Gets or sets the address of the macroblock.</summary>
    internal int Address { get; set; }

    /// <summary>Gets or sets the column of the macroblock.</summary>
    internal int Column { get; set; }

    /// <summary>Gets or sets the row of the macroblock in macroblocks: for a macroblock pair, the row of the pair times 2, plus 1 for the bottom macroblock.</summary>
    internal int Row { get; set; }

    /// <summary>Gets or sets a value indicating whether the macroblock is the bottom one of a macroblock pair.</summary>
    internal bool IsBottom { get; set; }

    /// <summary>Gets or sets a value indicating whether the macroblock is a field macroblock.</summary>
    internal bool Field { get; set; }

    /// <summary>Gets or sets the address of the macroblock to the left, or of the top macroblock of the pair to the left, or -1 when it is not available.</summary>
    internal int AddressA { get; set; }

    /// <summary>Gets or sets the address of the macroblock above, or of the top macroblock of the pair above, or -1 when it is not available.</summary>
    internal int AddressB { get; set; }

    /// <summary>Gets or sets the address of the macroblock above and to the right, or of the top macroblock of that pair, or -1 when it is not available.</summary>
    internal int AddressC { get; set; }

    /// <summary>Gets or sets the address of the macroblock above and to the left, or of the top macroblock of that pair, or -1 when it is not available.</summary>
    internal int AddressD { get; set; }

    /// <summary>Gets or sets the kind of the macroblock.</summary>
    internal H264FullKind Kind { get; set; }

    /// <summary>Gets or sets the prediction mode of an Intra16x16 macroblock.</summary>
    internal int Intra16x16Mode { get; set; }

    /// <summary>Gets or sets the intra prediction mode of the chroma of the macroblock.</summary>
    internal int ChromaMode { get; set; }

    /// <summary>Gets or sets the part of the coded block pattern that covers the luma 8x8 blocks.</summary>
    internal int CodedBlockPatternLuma { get; set; }

    /// <summary>Gets or sets the part of the coded block pattern that covers chroma: 0 for none, 1 for average levels only, 2 for average and detail levels.</summary>
    internal int CodedBlockPatternChroma { get; set; }

    /// <summary>Gets or sets a value indicating whether the macroblock uses the 8x8 transform.</summary>
    internal bool Transform8x8 { get; set; }

    /// <summary>Gets or sets the luma quantiser of the macroblock.</summary>
    internal int Quantiser { get; set; }

    /// <summary>Gets or sets a value indicating whether the macroblock skips the transform and the quantiser.</summary>
    internal bool Bypass { get; set; }

    /// <summary>Gets or sets the number of the raw macroblock type, which the slice type gives its numbering.</summary>
    internal int RawType { get; set; }

    /// <summary>Gets the sub-macroblock types of the four 8x8 blocks of a P_8x8 or B_8x8 macroblock.</summary>
    internal int[] SubTypes { get; } = new int[H264FullPicture.QuartersPerMacroblock];

    /// <summary>Gets the levels of the residual blocks of the three colour planes in raster order within each block: 16 values for each 4x4 block, or 64 for each 8x8 block.</summary>
    internal int[] Levels { get; } = new int[H264FullFrame.PlaneCount * PlaneSamples];

    /// <summary>Gets the average levels of the Intra16x16 blocks of the three colour planes, 16 for each.</summary>
    internal int[] AverageLevels { get; } = new int[H264FullFrame.PlaneCount * Samples4x4];

    /// <summary>Gets the average levels of the two chroma components, 8 for each.</summary>
    internal int[] ChromaAverageLevels { get; } = new int[ChromaComponents * ChromaBlocks];

    /// <summary>Gets the detail levels of the chroma blocks of the two chroma components, 16 for each of up to 8 blocks.</summary>
    internal int[] ChromaDetailLevels { get; } = new int[ChromaComponents * ChromaBlocks * Samples4x4];

    /// <summary>Gets which 4x4 blocks of each colour plane carry levels, as bits in raster order.</summary>
    internal int[] CodedBlocks { get; } = new int[H264FullFrame.PlaneCount];

    /// <summary>Gets which chroma blocks carry detail levels, for each of the two chroma components.</summary>
    internal int[] ChromaCodedBlocks { get; } = new int[ChromaComponents];

    /// <summary>Gets whether the average levels of each colour plane carry non-zero values.</summary>
    internal bool[] AverageCoded { get; } = new bool[H264FullFrame.PlaneCount];

    /// <summary>Gets whether the chroma average levels of each component carry non-zero values.</summary>
    internal bool[] ChromaAverageCoded { get; } = new bool[ChromaComponents];

    /// <summary>Gets the PCM samples of the macroblock when it is an I_PCM macroblock: luma, then first chroma, then second chroma.</summary>
    internal ushort[] PulseCodeModulationSamples { get; } = new ushort[H264FullFrame.PlaneCount * PlaneSamples];

    /// <summary>Gets which 4x4 blocks have their motion decided already for each list, as bits in raster order, which tells a neighbouring partition whether it can be used.</summary>
    internal int[] MotionDone { get; } = new int[2];

    /// <summary>Gets or sets the number of motion partitions the macroblock has.</summary>
    internal int PartitionCount { get; set; }

    /// <summary>Gets the column of each partition in luma samples.</summary>
    internal int[] PartitionX { get; } = new int[Samples4x4];

    /// <summary>Gets the row of each partition in luma samples.</summary>
    internal int[] PartitionY { get; } = new int[Samples4x4];

    /// <summary>Gets the width of each partition in luma samples.</summary>
    internal int[] PartitionWidth { get; } = new int[Samples4x4];

    /// <summary>Gets the height of each partition in luma samples.</summary>
    internal int[] PartitionHeight { get; } = new int[Samples4x4];

    /// <summary>Gets the lists each partition predicts from: bit 0 for list 0, bit 1 for list 1, 0 for a direct partition.</summary>
    internal int[] PartitionLists { get; } = new int[Samples4x4];

    /// <summary>Gets the 8x8 quarter each partition lies in.</summary>
    internal int[] PartitionQuarter { get; } = new int[Samples4x4];

    /// <summary>Gets the directional shape code of each partition.</summary>
    internal int[] PartitionShape { get; } = new int[Samples4x4];

    /// <summary>Clears what the macroblock keeps between macroblocks that must not carry over.</summary>
    internal void Reset()
    {
        Intra16x16Mode = 0;
        ChromaMode = 0;
        CodedBlockPatternLuma = 0;
        CodedBlockPatternChroma = 0;
        Transform8x8 = false;
        Bypass = false;
        Array.Clear(MotionDone);
        Array.Clear(CodedBlocks);
        Array.Clear(ChromaCodedBlocks);
        Array.Clear(AverageCoded);
        Array.Clear(ChromaAverageCoded);
    }
}
