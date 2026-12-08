// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>
/// Makes the macroblocks of a built clip. Each inter picture starts further along a cycle of every coding mode and a set of
/// short and long vector deltas, so the pictures of a clip between them use every mode with several vectors.
/// </summary>
/// <param name="random">The source of the coefficient levels.</param>
/// <param name="usesExtremeLevels">Whether the levels run up to the largest the token categories can code, rather than staying small.</param>
internal sealed class Vp6BuiltMacroblocks(Vp6TestRandom random, bool usesExtremeLevels)
{
    /// <summary>The most nonzero levels placed in one block, plus one.</summary>
    private const int MostLevels = 6;

    /// <summary>The largest level magnitude placed.</summary>
    private const int LargestMagnitude = 6;

    /// <summary>The number of low-frequency positions a level is placed in.</summary>
    private const int LowestPositions = 20;

    /// <summary>The macroblocks between two coded as fields in an interlaced picture.</summary>
    private const int FieldPeriod = 3;

    /// <summary>The block modes of a four-vector macroblock: none, delta, nearest and near.</summary>
    private const int BlockModeCount = 4;

    /// <summary>How far the cycle moves between two inter pictures; it shares no factor with the number of modes or deltas.</summary>
    private const int PictureStride = 7;

    /// <summary>The largest zero block count the Huffman coding can write, plus one.</summary>
    private const int ZeroBlockCounts = 74;

    /// <summary>The step between the zero block counts of neighbouring macroblocks.</summary>
    private const int ZeroBlockStep = 7;

    /// <summary>The macroblocks between two with sparse blocks in a Huffman picture.</summary>
    private const int SparsePeriod = 2;

    /// <summary>The coding modes in the order the clips cycle through them.</summary>
    private static readonly Vp6Mode[] Modes =
    [
        Vp6Mode.InterDelta,
        Vp6Mode.InterNearest,
        Vp6Mode.InterNear,
        Vp6Mode.GoldenDelta,
        Vp6Mode.GoldenNearest,
        Vp6Mode.GoldenNear,
        Vp6Mode.InterFourVectors,
        Vp6Mode.GoldenNoVector,
        Vp6Mode.InterNoVector,
        Vp6Mode.Intra,
    ];

    /// <summary>The coded vector deltas the clips cycle through: short and long, and positive and negative.</summary>
    private static readonly Vp6TestBlockVector[] Deltas =
    [
        new(0, 3, -2),
        new(0, 9, -10),
        new(0, -12, 5),
        new(0, 0, 7),
        new(0, -1, 0),
        new(0, 17, 3),
        new(0, -8, -8),
        new(0, 2, 15),
    ];

    /// <summary>Where in the cycle the next inter picture starts.</summary>
    private int _position;

    /// <summary>
    /// Gives the macroblocks of a Huffman picture counts of following empty blocks, and makes every other macroblock sparse so its
    /// blocks end at the second coefficient and write those counts.
    /// </summary>
    /// <param name="macroblocks">The macroblocks.</param>
    /// <returns>The same macroblocks, changed.</returns>
    internal static Vp6TestMacroblock[] WithZeroBlockCounts(Vp6TestMacroblock[] macroblocks)
    {
        for (var index = 0; index < macroblocks.Length; index++)
        {
            var macroblock = macroblocks[index];
            if (IsPhase(index, SparsePeriod, 1))
            {
                macroblock.Levels.AsSpan().Clear();
                for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
                {
                    macroblock.Levels[block * Vp6TestMacroblock.BlockLevels] = (short)(block + index);
                }
            }

            for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
            {
                macroblock.ZeroBlockRuns[block] = ((index * ZeroBlockStep) + block) % ZeroBlockCounts;
            }

            macroblocks[index] = macroblock with { CodesZeroFirst = IsPhase(index, FieldPeriod, 0) };
        }

        return macroblocks;
    }

    /// <summary>Makes the macroblocks of a key picture.</summary>
    /// <param name="count">The number of macroblocks.</param>
    /// <param name="isInterlaced">Whether some macroblocks are coded as two fields.</param>
    /// <returns>The macroblocks.</returns>
    internal Vp6TestMacroblock[] Intra(int count, bool isInterlaced)
    {
        var macroblocks = new Vp6TestMacroblock[count];
        for (var index = 0; index < count; index++)
        {
            macroblocks[index] = Levels(Vp6Mode.Intra) with { IsField = isInterlaced && IsPhase(index, FieldPeriod, 1) };
        }

        return macroblocks;
    }

    /// <summary>Makes the macroblocks of the next inter picture.</summary>
    /// <param name="count">The number of macroblocks.</param>
    /// <param name="isInterlaced">Whether some macroblocks are coded as two fields.</param>
    /// <returns>The macroblocks.</returns>
    internal Vp6TestMacroblock[] Inter(int count, bool isInterlaced)
    {
        var macroblocks = new Vp6TestMacroblock[count];
        for (var index = 0; index < count; index++)
        {
            var step = _position + index;
            var mode = Modes[step % Modes.Length];
            var delta = Deltas[step % Deltas.Length];
            macroblocks[index] = Levels(mode) with
            {
                DeltaX = delta.DeltaX,
                DeltaY = delta.DeltaY,
                IsField = isInterlaced && IsPhase(step, FieldPeriod, 1),
                BlockVectors = mode == Vp6Mode.InterFourVectors ? FourVectors(step) : [],
            };
        }

        _position += PictureStride;
        return macroblocks;
    }

    /// <summary>Tells whether a position falls at a given point of a repeating pattern.</summary>
    /// <param name="position">The position, which is never negative.</param>
    /// <param name="period">The length of the pattern.</param>
    /// <param name="phase">The point of the pattern.</param>
    /// <returns>Whether the position falls at the point.</returns>
    private static bool IsPhase(int position, int period, uint phase) => (uint)position % (uint)period == phase;

    /// <summary>Makes the four block vectors of a macroblock, using every block mode.</summary>
    /// <param name="step">Where in the cycle the macroblock falls.</param>
    /// <returns>The block vectors.</returns>
    private static Vp6TestBlockVector[] FourVectors(int step)
    {
        var blocks = new Vp6TestBlockVector[BlockModeCount];
        for (var block = 0; block < blocks.Length; block++)
        {
            var delta = Deltas[(step + block) % Deltas.Length];
            blocks[block] = new((step + block) % BlockModeCount, delta.DeltaX, delta.DeltaY);
        }

        return blocks;
    }

    /// <summary>Makes a macroblock with a few small levels in each block, as an encoder's output looks.</summary>
    /// <param name="mode">The coding mode.</param>
    /// <returns>The macroblock.</returns>
    private Vp6TestMacroblock Levels(Vp6Mode mode)
    {
        if (usesExtremeLevels)
        {
            return Vp6TestClips.RandomLevels(random, mode);
        }

        var macroblock = new Vp6TestMacroblock(mode);
        for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
        {
            var count = random.Next(MostLevels);
            for (var level = 0; level < count; level++)
            {
                var magnitude = random.Next(1, LargestMagnitude + 1);
                var index = (block * Vp6TestMacroblock.BlockLevels) + random.Next(LowestPositions);
                macroblock.Levels[index] = (short)(random.NextIsNegative() ? -magnitude : magnitude);
            }
        }

        return macroblock;
    }
}
