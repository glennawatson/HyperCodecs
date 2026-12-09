// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>What one test macroblock codes.</summary>
/// <param name="Mode">The coding mode; ignored in a key picture.</param>
internal sealed record Vp6TestMacroblock(Vp6Mode Mode)
{
    /// <summary>The coefficients per block.</summary>
    internal const int BlockLevels = 64;

    /// <summary>Gets a value indicating whether the macroblock is coded as two fields.</summary>
    internal bool IsField { get; init; }

    /// <summary>Gets the coded horizontal vector delta of a delta mode.</summary>
    internal int DeltaX { get; init; }

    /// <summary>Gets the coded vertical vector delta of a delta mode.</summary>
    internal int DeltaY { get; init; }

    /// <summary>Gets the four luma block vectors of a four-vector macroblock.</summary>
    internal Vp6TestBlockVector[] BlockVectors { get; init; } = [];

    /// <summary>Gets the quantized level of each coded index of each of the six blocks.</summary>
    internal short[] Levels { get; init; } = new short[Vp6Geometry.BlocksPerMacroblock * BlockLevels];

    /// <summary>Gets the Huffman zero-block count of each block, written whenever the decoder reads one.</summary>
    internal int[] ZeroBlockRuns { get; init; } = new int[Vp6Geometry.BlocksPerMacroblock];

    /// <summary>Gets a value indicating whether a Huffman block with only zeros codes a zero first coefficient rather than ending at once.</summary>
    internal bool CodesZeroFirst { get; init; }

    /// <summary>Makes a macroblock whose blocks code only the given first coefficients.</summary>
    /// <param name="mode">The coding mode.</param>
    /// <param name="firsts">The first coefficient of each block, up to six.</param>
    /// <returns>The macroblock.</returns>
    internal static Vp6TestMacroblock WithFirsts(Vp6Mode mode, params ReadOnlySpan<short> firsts)
    {
        var macroblock = new Vp6TestMacroblock(mode);
        for (var block = 0; block < firsts.Length; block++)
        {
            macroblock.Levels[block * BlockLevels] = firsts[block];
        }

        return macroblock;
    }
}
