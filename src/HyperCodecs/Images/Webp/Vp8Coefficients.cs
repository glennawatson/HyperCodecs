// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Reads quantized VP8 tokens and reconstructs a coefficient block.</summary>
internal static class Vp8Coefficients
{
    /// <summary>The edge length of a coefficient block.</summary>
    internal const int Edge = 4;

    /// <summary>The number of coefficients in one block.</summary>
    internal const int BlockSize = Edge * Edge;

    /// <summary>The token plane for luma blocks sharing a Walsh block of average coefficients.</summary>
    internal const int LumaWithWalsh = 0;

    /// <summary>The token plane for the Walsh transform.</summary>
    internal const int Walsh = 1;

    /// <summary>The token plane for both chroma components.</summary>
    internal const int Chroma = 2;

    /// <summary>The token plane for independently predicted luma blocks.</summary>
    internal const int Luma = 3;

    /// <summary>The first token with a supplementary magnitude.</summary>
    internal const int FirstCategory = 5;

    /// <summary>The next branch after skipping the end-of-block check.</summary>
    internal const int PostZeroBranch = 2;

    /// <summary>The largest context value for a preceding coefficient magnitude.</summary>
    internal const int MaximumContext = 2;

    /// <summary>The number of nodes in a coefficient probability context.</summary>
    private const int NodeCount = 11;

    /// <summary>The total number of coefficient bands.</summary>
    private const int BandCount = 8;

    /// <summary>The total number of contexts within a band.</summary>
    private const int ContextCount = 3;

    /// <summary>The token indicating the remaining coefficients are zero.</summary>
    private const int End = 11;

    /// <summary>Gets the tree positions for VP8 coefficient tokens.</summary>
    internal static ReadOnlySpan<sbyte> Tree =>
        [-0x0B, 0x02, 0x00, 0x04, -0x01, 0x06, 0x08, 0x0C, -0x02, 0x0A, -0x03, -0x04, 0x0E, 0x10, -0x05, -0x06, 0x12, 0x14, -0x07, -0x08, -0x09, -0x0A];

    /// <summary>Gets the raster positions in scan order within a block.</summary>
    internal static ReadOnlySpan<byte> RasterOrder => [0x00, 0x01, 0x04, 0x08, 0x05, 0x02, 0x03, 0x06, 0x09, 0x0C, 0x0D, 0x0A, 0x07, 0x0B, 0x0E, 0x0F];

    /// <summary>Gets the lower bound of each supplementary magnitude category.</summary>
    internal static ReadOnlySpan<byte> CategoryBase => [0x05, 0x07, 0x0B, 0x13, 0x23, 0x43];

    /// <summary>Gets the probability band for each coefficient position.</summary>
    private static ReadOnlySpan<byte> Bands => [0x00, 0x01, 0x02, 0x03, 0x06, 0x04, 0x05, 0x06, 0x06, 0x06, 0x06, 0x06, 0x06, 0x06, 0x06, 0x07];

    /// <summary>Reads one VP8 block, multiplying each input coefficient by its quantizer.</summary>
    /// <param name="bits">The coefficient partition decoder.</param>
    /// <param name="probabilities">The updated frame coefficient probabilities.</param>
    /// <param name="coding">The plane and quantizer values.</param>
    /// <param name="context">The initial context from left and top coefficients.</param>
    /// <param name="output">The coefficient block in raster order.</param>
    /// <returns>The last nonzero scan position plus one, or zero for an empty block.</returns>
    internal static int Read(
        scoped ref Vp8Boolean bits,
        scoped ReadOnlySpan<byte> probabilities,
        Vp8CoefficientCoding coding,
        int context,
        scoped Span<short> output)
    {
        output.Clear();
        var first = coding.Plane == LumaWithWalsh ? 1 : 0;
        var root = 0;
        var end = 0;
        for (var position = first; position < BlockSize; position++)
        {
            var model = GetModel(probabilities, coding.Plane, position, context);
            var token = bits.Symbol(Tree, model, root);
            if (token == End)
            {
                break;
            }

            root = token == 0 ? PostZeroBranch : 0;
            context = Math.Min(token, MaximumContext);
            if (token == 0)
            {
                continue;
            }

            var factor = position == 0 ? coding.ConstantCoefficientQuantizer : coding.RemainingCoefficientQuantizer;
            var magnitude = Magnitude(ref bits, token);
            var coefficient = bits.Flag() ? -magnitude * factor : magnitude * factor;
            output[RasterOrder[position]] = (short)coefficient;
            end = position + 1;
        }

        return end;
    }

    /// <summary>Gets the coefficient tree probabilities for one position and prior context.</summary>
    /// <param name="probabilities">The frame coefficient probability table.</param>
    /// <param name="plane">The VP8 coefficient plane type.</param>
    /// <param name="position">The coefficient index in zigzag order.</param>
    /// <param name="context">The context from an earlier coefficient or the adjacent blocks.</param>
    /// <returns>The probabilities for the tree's eleven interior nodes.</returns>
    internal static ReadOnlySpan<byte> GetModel(ReadOnlySpan<byte> probabilities, int plane, int position, int context)
    {
        var offset = ((((plane * BandCount) + Bands[position]) * ContextCount) + context) * NodeCount;
        return probabilities.Slice(offset, NodeCount);
    }

    /// <summary>Returns the fixed bit probabilities for a magnitude category.</summary>
    /// <param name="category">The category index.</param>
    /// <returns>The bit probabilities ordered most significant first.</returns>
    internal static ReadOnlySpan<byte> CategoryProbabilities(int category) =>
        category switch
        {
            0x00 => [0x9F],
            0x01 => [0xA5, 0x91],
            0x02 => [0xAD, 0x94, 0x8C],
            0x03 => [0xB0, 0x9B, 0x8C, 0x87],
            0x04 => [0xB4, 0x9D, 0x8D, 0x86, 0x82],
            _ => [0xFE, 0xFE, 0xF3, 0xE6, 0xC4, 0xB1, 0x99, 0x8C, 0x85, 0x82, 0x81],
        };

    /// <summary>Expands the range encoded after a coefficient token, if any.</summary>
    /// <param name="bits">The coefficient partition decoder.</param>
    /// <param name="token">The coefficient token.</param>
    /// <returns>The positive magnitude.</returns>
    private static int Magnitude(scoped ref Vp8Boolean bits, int token)
    {
        if (token < FirstCategory)
        {
            return token;
        }

        var category = token - FirstCategory;
        var offset = 0;
        foreach (var probability in CategoryProbabilities(category))
        {
            offset = (offset << 1) | bits.Read(probability);
        }

        return CategoryBase[category] + offset;
    }
}
