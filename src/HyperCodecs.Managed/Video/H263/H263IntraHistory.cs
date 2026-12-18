// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Retains the first coefficient row and column needed for Annex I prediction.</summary>
internal sealed class H263IntraHistory
{
    /// <summary>The coefficient width and height of one transform block.</summary>
    private const int Side = JpegDiscreteCosineTransformOrder.Side;

    /// <summary>The number of adjacent blocks across or down a luma macroblock.</summary>
    private const int LumaBlocksAcross = 2;

    /// <summary>The two luma positions and two component positions retained at each macroblock edge.</summary>
    private const int EdgeBlocks = 4;

    /// <summary>The neutral constant coefficient used when a predictor is unavailable.</summary>
    private const int NeutralCoefficient = 1_024;

    /// <summary>The transform coefficient bound before the inverse transform.</summary>
    private const int CoefficientLimit = 2_048;

    /// <summary>The blocks just to the left, indexed by luma row or chroma plane.</summary>
    private readonly short[] _left = new short[EdgeBlocks * Side];

    /// <summary>The most recent block above each coefficient column in the picture.</summary>
    private short[] _above = [];

    /// <summary>Clips a complete 8-by-8 coefficient block before its edges and samples are used.</summary>
    /// <param name="coefficients">The reconstructed coefficients in natural order.</param>
    /// <param name="vectorize">Whether to clamp with vectors.</param>
    internal static void ClipCoefficients(Span<int> coefficients, bool vectorize)
    {
        const int MinimumCoefficient = -CoefficientLimit;
        const int MaximumCoefficient = CoefficientLimit - 1;
        if (vectorize)
        {
            var minimum = new Vector<int>(MinimumCoefficient);
            var maximum = new Vector<int>(MaximumCoefficient);
            var vectors = MemoryMarshal.Cast<int, Vector<int>>(coefficients);
            for (var index = 0; index < vectors.Length; index++)
            {
                vectors[index] = Vector.Min(Vector.Max(vectors[index], minimum), maximum);
            }

            return;
        }

        for (var index = 0; index < coefficients.Length; index++)
        {
            coefficients[index] = Math.Clamp(coefficients[index], MinimumCoefficient, MaximumCoefficient);
        }
    }

    /// <summary>Resets the predictors for a new picture, growing the row workspace only when needed.</summary>
    /// <param name="macroblockColumns">The coded width in macroblocks.</param>
    internal void StartPicture(int macroblockColumns)
    {
        var required = macroblockColumns * EdgeBlocks * Side;
        if (_above.Length < required)
        {
            _above = new short[required];
        }
        else
        {
            _above.AsSpan(0, required).Clear();
        }
    }

    /// <summary>Clears the blocks to the left at the start of a row.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void StartRow() => _left.AsSpan().Clear();

    /// <summary>Prevents prediction from crossing an explicit group header.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void StartGroup() => _above.AsSpan().Clear();

    /// <summary>Clears the range of upper predictors touched by a new slice.</summary>
    /// <param name="firstColumn">The first macroblock column of the slice's row scan.</param>
    /// <param name="columns">The number of columns in that scan.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void StartSlice(int firstColumn, int columns) => _above.AsSpan(firstColumn * EdgeBlocks * Side, columns * EdgeBlocks * Side).Clear();

    /// <summary>Marks the edges of an inter or skipped macroblock as unavailable to later intra blocks.</summary>
    /// <param name="column">The macroblock column.</param>
    internal void SkipMacroblock(int column)
    {
        var start = column * EdgeBlocks * Side;
        for (var block = 0; block < EdgeBlocks; block++)
        {
            var offset = block * Side;
            _above[start + offset] = 0;
            _left[offset] = 0;
        }
    }

    /// <summary>Adds the available neighbors' prediction to a block of coefficients.</summary>
    /// <param name="coefficients">The coefficients to update in natural order.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="block">The block in macroblock coding order.</param>
    /// <param name="prediction">The macroblock's Annex I prediction mode.</param>
    internal void AddPrediction(Span<int> coefficients, int column, int block, H263IntraPrediction prediction)
    {
        var above = GetAbove(column, block);
        var left = GetLeft(block);
        switch (prediction)
        {
            case H263IntraPrediction.FromAbove:
            {
                AddFromEdge(coefficients, above, 1);
                break;
            }

            case H263IntraPrediction.FromLeft:
            {
                AddFromEdge(coefficients, left, Side);
                break;
            }

            default:
            {
                coefficients[0] += PredictConstant(above[0], left[0]);
                break;
            }
        }
    }

    /// <summary>Clips the reconstructed coefficients and retains their prediction edges.</summary>
    /// <param name="coefficients">The reconstructed coefficients before clipping.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="block">The block in coding order.</param>
    internal void CompleteBlock(Span<int> coefficients, int column, int block)
    {
        ClipCoefficients(coefficients, Vector.IsHardwareAccelerated);
        coefficients[0] = Math.Clamp(coefficients[0] | 1, 0, CoefficientLimit - 1);
        var above = GetAbove(column, block);
        var left = GetLeft(block);
        var constantMarker = (short)(coefficients[0] + 1);
        above[0] = constantMarker;
        left[0] = constantMarker;
        for (var offset = 1; offset < Side; offset++)
        {
            above[offset] = (short)coefficients[offset];
            left[offset] = (short)coefficients[offset * Side];
        }
    }

    /// <summary>Uses the sole available constant or averages two available constants with truncation.</summary>
    /// <param name="above">The upper constant plus one, or zero when unavailable.</param>
    /// <param name="left">The left constant plus one, or zero when unavailable.</param>
    /// <returns>The unshifted prediction.</returns>
    private static int PredictConstant(int above, int left)
    {
        if (above == 0 || left == 0)
        {
            var available = above + left;
            return available == 0 ? NeutralCoefficient : available - 1;
        }

        return ((above + left) >> 1) - 1;
    }

    /// <summary>Adds the constant and the row or column predicted by one neighbor.</summary>
    /// <param name="coefficients">The block's coefficients in natural order.</param>
    /// <param name="edge">The neighbor's retained coefficients and availability marker.</param>
    /// <param name="stride">The distance between adjacent predicted coefficients in the current block.</param>
    private static void AddFromEdge(Span<int> coefficients, ReadOnlySpan<short> edge, int stride)
    {
        if (edge[0] == 0)
        {
            coefficients[0] += NeutralCoefficient;
            return;
        }

        coefficients[0] += edge[0] - 1;
        for (var offset = 1; offset < Side; offset++)
        {
            coefficients[offset * stride] += edge[offset];
        }
    }

    /// <summary>Locates the prior block on the same component and column.</summary>
    /// <param name="column">The macroblock column.</param>
    /// <param name="block">The block in macroblock order.</param>
    /// <returns>The neighbor's edge coefficients.</returns>
    private Span<short> GetAbove(int column, int block)
    {
        var slot = block < H263ResidualBlocks.LumaBlocks ? block % LumaBlocksAcross : block - LumaBlocksAcross;
        return _above.AsSpan(((column * EdgeBlocks) + slot) * Side, Side);
    }

    /// <summary>Locates the prior block on the same component and row.</summary>
    /// <param name="block">The block in macroblock order.</param>
    /// <returns>The neighbor's edge coefficients.</returns>
    private Span<short> GetLeft(int block)
    {
        var slot = block < H263ResidualBlocks.LumaBlocks ? block / LumaBlocksAcross : block - LumaBlocksAcross;
        return _left.AsSpan(slot * Side, Side);
    }
}
