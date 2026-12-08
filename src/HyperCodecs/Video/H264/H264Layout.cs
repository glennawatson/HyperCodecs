// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The sizes of the blocks a macroblock is made of, and the quantiser constants that go with them.</summary>
internal static class H264Layout
{
    /// <summary>The 4x4 luma blocks in a macroblock.</summary>
    internal const int LumaBlocks = 16;

    /// <summary>The 4x4 blocks along one side of a macroblock's luma.</summary>
    internal const int BlocksPerRow = 4;

    /// <summary>The samples in a 4x4 block.</summary>
    internal const int BlockSamples = 16;

    /// <summary>The samples along one side of a 4x4 block.</summary>
    internal const int BlockSide = 4;

    /// <summary>The 4x4 blocks in the chroma of one component of a macroblock of 4:2:0 video.</summary>
    internal const int ChromaBlocks = 4;

    /// <summary>The 4x4 blocks along one side of the chroma of a macroblock of 4:2:0 video.</summary>
    internal const int ChromaBlocksPerRow = 2;

    /// <summary>The chroma components.</summary>
    internal const int Components = 2;

    /// <summary>The samples along one side of a macroblock's luma.</summary>
    internal const int MacroblockLuma = 16;

    /// <summary>The samples along one side of a macroblock's chroma in 4:2:0 video.</summary>
    internal const int MacroblockChroma = 8;

    /// <summary>The coefficients of a block whose DC value is coded separately.</summary>
    internal const int DetailCoefficients = 15;

    /// <summary>The steps of the quantiser that double the scale.</summary>
    internal const int QuantiserPerOctave = 6;

    /// <summary>The values the quantiser can have.</summary>
    internal const int QuantiserRange = 52;

    /// <summary>The bits of the remaining Intra 4x4 prediction mode.</summary>
    internal const int RemainingModeBits = 3;

    /// <summary>The index of the last block in a row or column of luma blocks.</summary>
    internal const int LastBlock = 3;

    /// <summary>The bits in a sample.</summary>
    internal const int SampleBits = 8;

    /// <summary>The largest quantiser change one macroblock can carry in either direction.</summary>
    private const int HalfQuantiserRange = 26;

    /// <summary>Checks that a quantiser is one the standard allows.</summary>
    /// <param name="quantizer">The quantiser of a slice.</param>
    /// <param name="bitDepthOffset">The extra range below zero that a bit depth above 8 adds.</param>
    /// <returns>Whether it is in range.</returns>
    internal static bool IsQuantizer(int quantizer, int bitDepthOffset) => quantizer >= -bitDepthOffset && quantizer < QuantiserRange;

    /// <summary>Applies a quantiser change to the quantiser, wrapping around the range of quantisers.</summary>
    /// <param name="quantizer">The quantiser before the macroblock.</param>
    /// <param name="delta">The coded change.</param>
    /// <returns>The quantiser of the macroblock.</returns>
    /// <exception cref="InvalidDataException">The change is outside what the standard allows.</exception>
    internal static int NextQuantizer(int quantizer, int delta)
    {
        if (delta is < -HalfQuantiserRange or >= HalfQuantiserRange)
        {
            throw new InvalidDataException("An H.264 quantiser change is not valid.");
        }

        return (quantizer + delta + QuantiserRange) % QuantiserRange;
    }
}
