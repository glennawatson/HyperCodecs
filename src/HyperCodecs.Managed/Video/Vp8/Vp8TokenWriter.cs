// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Writes VP8 coefficient tokens with the contextual RFC 6386 §13 probability models.</summary>
internal static class Vp8TokenWriter
{
    /// <summary>Gets each token's path from the root, prefixed by a length sentinel.</summary>
    private static ReadOnlySpan<byte> TokenCodes => [0x06, 0x0E, 0x3C, 0x7A, 0x7B, 0x7C, 0x7D, 0xFC, 0xFD, 0xFE, 0xFF, 0x02];

    /// <summary>Writes one luma or chroma block and returns the count through its last nonzero coefficient.</summary>
    /// <param name="bits">The residual partition writer.</param>
    /// <param name="coefficients">The sixteen quantized coefficients in raster order.</param>
    /// <param name="plane">The VP8 coefficient plane type.</param>
    /// <param name="context">The number of nonzero top and left coefficient blocks.</param>
    /// <returns>The number of positions through the last nonzero coefficient, or zero.</returns>
    internal static int Write(scoped ref Vp8BoolWriter bits, scoped ReadOnlySpan<short> coefficients, int plane, int context)
    {
        var scan = Vp8Coefficients.RasterOrder;
        var end = EndPosition(coefficients, scan);
        var root = 0;
        for (var index = 0; index < end; index++)
        {
            var coefficient = coefficients[scan[index]];
            var model = Vp8Coefficients.GetModel(Vp8Tables.CoefficientDefaults, plane, index, context);
            var token = WriteCoefficient(ref bits, model, root, coefficient);
            context = Math.Min(token, Vp8Coefficients.MaximumContext);
            root = token == 0 ? Vp8Coefficients.PostZeroBranch : 0;
        }

        if (end < Vp8Coefficients.BlockSize)
        {
            var model = Vp8Coefficients.GetModel(Vp8Tables.CoefficientDefaults, plane, end, context);
            bits.Write(false, model[0]); // EOB is the zero branch at the root.
        }

        return end;
    }

    /// <summary>Returns the first index after the nonzero coefficients in zigzag order.</summary>
    /// <param name="coefficients">The quantized coefficients in raster order.</param>
    /// <param name="scan">The mapping from zigzag scan to raster positions.</param>
    /// <returns>The coefficient count that precedes the end token.</returns>
    private static int EndPosition(ReadOnlySpan<short> coefficients, ReadOnlySpan<byte> scan)
    {
        for (var end = scan.Length; end > 0; end--)
        {
            if (coefficients[scan[end - 1]] != 0)
            {
                return end;
            }
        }

        return 0;
    }

    /// <summary>Writes one token, its supplementary magnitude if any, and the sign of nonzero values.</summary>
    /// <param name="bits">The residual partition writer.</param>
    /// <param name="model">The probabilities for the coefficient tree's nodes.</param>
    /// <param name="root">The initial node, excluding EOB after a zero token.</param>
    /// <param name="coefficient">The signed quantized value.</param>
    /// <returns>The written token.</returns>
    private static int WriteCoefficient(scoped ref Vp8BoolWriter bits, scoped ReadOnlySpan<byte> model, int root, int coefficient)
    {
        var magnitude = Math.Abs(coefficient);
        var category = FindCategory(magnitude);
        var token = category < 0 ? magnitude : category + Vp8Coefficients.FirstCategory;
        WriteToken(ref bits, model, root, token);
        if (category >= 0)
        {
            WriteOffset(ref bits, category, magnitude - Vp8Coefficients.CategoryBase[category]);
        }

        if (coefficient != 0)
        {
            bits.Flag(coefficient < 0);
        }

        return token;
    }

    /// <summary>Finds the rightmost magnitude category whose lower bound does not exceed the coefficient.</summary>
    /// <param name="magnitude">The absolute quantized coefficient.</param>
    /// <returns>The category index, or minus one for a literal token.</returns>
    private static int FindCategory(int magnitude)
    {
        if (magnitude < Vp8Coefficients.FirstCategory)
        {
            return -1;
        }

        // Categories 1 to 6 start at 2^k + 3, except that category 6 also covers all higher values.
        const int CategoryBias = 3;
        var category = BitOperations.Log2((uint)(magnitude - CategoryBias)) - 1;
        return Math.Min(Vp8Coefficients.CategoryBase.Length - 1, category);
    }

    /// <summary>Follows the coded bits through the same probability tree used by the reader.</summary>
    /// <param name="bits">The residual partition writer.</param>
    /// <param name="model">The probabilities for this coefficient.</param>
    /// <param name="root">The first branch to visit.</param>
    /// <param name="token">The leaf to select.</param>
    private static void WriteToken(scoped ref Vp8BoolWriter bits, scoped ReadOnlySpan<byte> model, int root, int token)
    {
        var code = TokenCodes[token];
        var mask = 1 << (BitOperations.Log2(code) - 1);
        if (root != 0)
        {
            mask >>= 1;
        }

        var tree = Vp8Coefficients.Tree;
        var node = root;
        while (mask != 0)
        {
            var branch = (code & mask) != 0;
            bits.Write(branch, model[node >> 1]);
            node = tree[node + (branch ? 1 : 0)];
            mask >>= 1;
        }
    }

    /// <summary>Writes the extra magnitude bits in most-significant bit order.</summary>
    /// <param name="bits">The residual partition writer.</param>
    /// <param name="category">The magnitude probability model.</param>
    /// <param name="offset">The offset above that category's base magnitude.</param>
    private static void WriteOffset(scoped ref Vp8BoolWriter bits, int category, int offset)
    {
        var probabilities = Vp8Coefficients.CategoryProbabilities(category);
        var shift = probabilities.Length - 1;
        foreach (var probability in probabilities)
        {
            bits.Write(((offset >> shift) & 1) != 0, probability);
            shift--;
        }
    }
}
