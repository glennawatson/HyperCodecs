// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The sizes that the macroblock layer of ISO/IEC 14496-2 is built from.</summary>
internal static class Mpeg4Constants
{
    /// <summary>The number of luminance samples across a macroblock.</summary>
    internal const int MacroblockSide = 16;

    /// <summary>The number of samples across a transform block.</summary>
    internal const int BlockSide = 8;

    /// <summary>The number of coefficients in a transform block.</summary>
    internal const int BlockLength = 64;

    /// <summary>The number of luminance blocks in a macroblock.</summary>
    internal const int LuminanceBlocks = 4;

    /// <summary>The number of blocks in a macroblock.</summary>
    internal const int BlocksPerMacroblock = 6;

    /// <summary>The number of luminance blocks across a macroblock.</summary>
    internal const int LuminanceBlocksAcross = 2;

    /// <summary>The index of the top right luminance block.</summary>
    internal const int SecondLuminanceBlock = 1;

    /// <summary>The index of the bottom left luminance block.</summary>
    internal const int ThirdLuminanceBlock = 2;

    /// <summary>The index of the bottom right luminance block.</summary>
    internal const int FourthLuminanceBlock = 3;

    /// <summary>The index of the first block of the first colour plane.</summary>
    internal const int FirstChromaBlock = 4;

    /// <summary>The index of the block of the second colour plane.</summary>
    internal const int SecondChromaBlock = 5;

    /// <summary>The number of values kept for the coefficient prediction of one block: the first column and the first row without the shared corner.</summary>
    internal const int PredictionValues = 16;

    /// <summary>The number of coefficients in one edge of a block that coefficient prediction uses.</summary>
    internal const int EdgeValues = 7;

    /// <summary>The value an unavailable block predicts for its constant coefficient.</summary>
    internal const int DefaultPrediction = 1024;

    /// <summary>The largest value a dequantised coefficient takes.</summary>
    internal const int MaximumCoefficient = 2047;

    /// <summary>The smallest value a dequantised coefficient takes.</summary>
    internal const int MinimumCoefficient = -2048;

    /// <summary>The motion vector units of a whole sample with half sample precision.</summary>
    internal const int HalfSampleUnits = 2;

    /// <summary>The motion vector units of a whole sample with quarter sample precision.</summary>
    internal const int QuarterSampleUnits = 4;

    /// <summary>The number of motion directions of a macroblock, forward and backward.</summary>
    internal const int Directions = 2;

    /// <summary>The number of fields in a frame.</summary>
    internal const int Fields = 2;

    /// <summary>The number of motion vectors a macroblock stores: one per luminance block.</summary>
    internal const int VectorsPerMacroblock = 4;

    /// <summary>The number of bits that hold a motion vector range code.</summary>
    internal const int RangeCodeBits = 3;

    /// <summary>The most bits of a start code resynchronisation prefix zero run that a header can have.</summary>
    internal const int MaximumPrefixBits = 32;

    /// <summary>The number of bits of the resynchronisation marker of an intra picture, counting its terminating one.</summary>
    internal const int IntraMarkerBits = 16;

    /// <summary>The number of bits in the macroblock number field when the picture has this many macroblocks.</summary>
    internal const int MarkerExtraBits = 15;
}
