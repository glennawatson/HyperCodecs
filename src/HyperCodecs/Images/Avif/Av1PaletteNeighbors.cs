// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Ranks prior palette indices by the AV1 neighboring weights.</summary>
internal static class Av1PaletteNeighbors
{
    /// <summary>The context for three distinct neighbors.</summary>
    private const int AllDistinct = 1;

    /// <summary>The context when the diagonal repeats one cardinal neighbor.</summary>
    private const int DiagonalRepeat = 2;

    /// <summary>The context when the two cardinal neighbors agree.</summary>
    private const int CardinalRepeat = 3;

    /// <summary>The context when all three neighbors agree.</summary>
    private const int AllEqual = 4;

    /// <summary>The width of one packed palette index.</summary>
    private const int IndexBits = 8;

    /// <summary>Finds the palette index permutation and cumulative distribution context for a position other than the origin.</summary>
    /// <param name="map">The indices already available at neighboring positions.</param>
    /// <param name="width">The map's row stride.</param>
    /// <param name="row">The current row.</param>
    /// <param name="column">The current column.</param>
    /// <returns>The permutation for the next symbol.</returns>
    internal static Av1PaletteOrder GetOrder(ReadOnlySpan<byte> map, int width, int row, int column)
    {
        // AV1 §5.11.50: the left and upper indices each have weight two; the diagonal has weight one.
        var position = (row * width) + column;
        if (row == 0 || column == 0)
        {
            return Promote(row == 0 ? map[position - 1] : map[position - width], 0);
        }

        return Rank(map[position - 1], map[position - width], map[position - width - 1]);
    }

    /// <summary>Orders the distinct neighbors by descending score, then ascending palette index.</summary>
    /// <param name="left">The left index.</param>
    /// <param name="above">The upper index.</param>
    /// <param name="diagonal">The upper-left index.</param>
    /// <returns>The nonzero scores in coded order.</returns>
    private static Av1PaletteOrder Rank(byte left, byte above, byte diagonal)
    {
        if (left == above)
        {
            return left == diagonal ? Promote(left, AllEqual) : Promote(left, diagonal, CardinalRepeat);
        }

        if (left == diagonal || above == diagonal)
        {
            return Promote(diagonal, left == diagonal ? above : left, DiagonalRepeat);
        }

        var first = Math.Min(left, above);
        var second = Math.Max(left, above);
        var packed = first | ((uint)second << IndexBits) | ((uint)diagonal << (IndexBits + IndexBits));
        const int Three = 3;
        return new(packed, (1U << left) | (1U << above) | (1U << diagonal), Three, AllDistinct);
    }

    /// <summary>Promotes one neighbor ahead of the otherwise sorted indices.</summary>
    /// <param name="first">The leading index.</param>
    /// <param name="context">The probability row.</param>
    /// <returns>The palette permutation.</returns>
    private static Av1PaletteOrder Promote(byte first, int context) => new(first, 1U << first, 1, context);

    /// <summary>Promotes two neighbors ahead of the otherwise sorted indices.</summary>
    /// <param name="first">The leading index.</param>
    /// <param name="second">The second index.</param>
    /// <param name="context">The probability row.</param>
    /// <returns>The palette permutation.</returns>
    private static Av1PaletteOrder Promote(byte first, byte second, int context) =>
        new(first | ((uint)second << IndexBits), (1U << first) | (1U << second), Av1Palette.MinimumColors, context);
}
