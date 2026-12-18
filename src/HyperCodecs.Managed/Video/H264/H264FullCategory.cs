// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The block categories (ctxBlockCat) of Table 9-42 of ITU-T H.264, which say what kind of residual block is read.</summary>
internal static class H264FullCategory
{
    /// <summary>The average levels of the 4x4 blocks of an Intra16x16 macroblock, which are coded together as one block.</summary>
    internal const int LumaAverage = 0;

    /// <summary>The detail levels of a 4x4 block of an Intra16x16 macroblock, which are all but the average level.</summary>
    internal const int LumaDetail = 1;

    /// <summary>The levels of a 4x4 luma block.</summary>
    internal const int Luma4x4 = 2;

    /// <summary>The average levels of the chroma blocks of a 4:2:0 or 4:2:2 macroblock, which are coded together as one block.</summary>
    internal const int ChromaAverage = 3;

    /// <summary>The detail levels of a chroma block of a 4:2:0 or 4:2:2 macroblock.</summary>
    internal const int ChromaDetail = 4;

    /// <summary>The levels of an 8x8 luma block.</summary>
    internal const int Luma8x8 = 5;

    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The count four: a weight, a shift or a distance of four, such as the width of a 4x4 block.</summary>
    private const int Fourfold = 4;

    /// <summary>Gets the category of a kind of block in a colour plane that is coded like luma.</summary>
    /// <param name="plane">The colour plane, 0 for luma, 1 for first chroma and 2 for second chroma.</param>
    /// <param name="lumaCategory">The category the kind of block has in the luma plane: <see cref="LumaAverage"/>, <see cref="LumaDetail"/>, <see cref="Luma4x4"/> or <see cref="Luma8x8"/>.</param>
    /// <returns>The category.</returns>
    internal static int ForPlane(int plane, int lumaCategory)
    {
        if (plane == 0)
        {
            return lumaCategory;
        }

        // The first chroma plane uses categories 6 to 9 and the second 10 to 13, each in the order average, detail, 4x4, 8x8.
        var kind = lumaCategory == Luma8x8 ? Thrice : lumaCategory;
        return Twice + (plane * Fourfold) + kind;
    }
}
