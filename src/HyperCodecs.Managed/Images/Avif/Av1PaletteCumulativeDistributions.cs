// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Provides the default AV1 luma palette distributions.</summary>
internal static class Av1PaletteCumulativeDistributions
{
    /// <summary>The number of neighbor contexts for each color count.</summary>
    internal const int Contexts = 5;

    /// <summary>The number of size symbols, from two through eight.</summary>
    private const int SizeSymbols = Av1Palette.MaximumColors - Av1Palette.MinimumColors + 1;

    /// <summary>Gets the default size cumulative distributions from AV1 §9.4, for 8, 16, 32 and 64-pixel square blocks.</summary>
    private static ReadOnlySpan<ushort> SizeProbabilities =>
    [
        0x1F10, 0x32C8, 0x46E5, 0x53E6, 0x63B7, 0x7239, 0x8000,
        0x1E6C, 0x31C5, 0x43AD, 0x5014, 0x5EFB, 0x6F72, 0x8000,
        0x31B5, 0x4AEC, 0x5567, 0x6107, 0x6B8F, 0x75A8, 0x8000,
        0x3A5C, 0x513D, 0x54AE, 0x5E7A, 0x6999, 0x7147, 0x8000,
    ];

    /// <summary>Gets the default luma index cumulative distributions from AV1 §9.4, in color-count and context order.</summary>
    private static ReadOnlySpan<ushort> IndexProbabilities =>
    [
        0x7026, 0x8000,
        0x4000, 0x8000,
        0x2939, 0x8000,
        0x699C, 0x8000,
        0x7B73, 0x8000,

        0x6CE5, 0x771A, 0x8000,
        0x2D0C, 0x6461, 0x8000,
        0x1990, 0x761A, 0x8000,
        0x59EA, 0x6DA8, 0x8000,
        0x7CAB, 0x7E81, 0x8000,

        0x63E4, 0x6D8E, 0x755D, 0x8000,
        0x2506, 0x5456, 0x6A78, 0x8000,
        0x1C50, 0x68D5, 0x7480, 0x8000,
        0x4ADF, 0x5FA6, 0x6EBD, 0x8000,
        0x7AA8, 0x7C51, 0x7DFA, 0x8000,

        0x60CB, 0x694B, 0x6FA0, 0x764A, 0x8000,
        0x21DD, 0x4F8C, 0x5E09, 0x6DBD, 0x8000,
        0x109F, 0x6BAD, 0x72C1, 0x795B, 0x8000,
        0x4D98, 0x5C7A, 0x685C, 0x735A, 0x8000,
        0x7B9E, 0x7C95, 0x7D93, 0x7EAA, 0x8000,

        0x5A5C, 0x633F, 0x695A, 0x6F13, 0x7579, 0x8000,
        0x1D13, 0x435A, 0x50ED, 0x60BA, 0x6D4E, 0x8000,
        0x189C, 0x611E, 0x6940, 0x7070, 0x77CF, 0x8000,
        0x49E4, 0x596F, 0x62B3, 0x6B2B, 0x73D4, 0x8000,
        0x7A26, 0x7B3E, 0x7C40, 0x7D3B, 0x7E61, 0x8000,

        0x5A41, 0x626F, 0x6760, 0x6C24, 0x7103, 0x766E, 0x8000,
        0x1B26, 0x3C57, 0x4A08, 0x5899, 0x63DF, 0x6F93, 0x8000,
        0x1D88, 0x5BB2, 0x6392, 0x6A43, 0x70F9, 0x77F4, 0x8000,
        0x4870, 0x5765, 0x5F89, 0x6653, 0x6DD7, 0x755D, 0x8000,
        0x79DE, 0x7ADB, 0x7BB6, 0x7C8A, 0x7D7B, 0x7E87, 0x8000,

        0x54B9, 0x5D4B, 0x624B, 0x66F0, 0x6B72, 0x709B, 0x75F3, 0x8000,
        0x1AEC, 0x3C19, 0x45B0, 0x5466, 0x5EDF, 0x6881, 0x7214, 0x8000,
        0x1613, 0x5A8E, 0x61D2, 0x6796, 0x6D4E, 0x72D0, 0x78B4, 0x8000,
        0x4B95, 0x5832, 0x5F62, 0x658A, 0x6B84, 0x7167, 0x76F0, 0x8000,
        0x7934, 0x7A26, 0x7B10, 0x7BD9, 0x7CB7, 0x7D99, 0x7E88, 0x8000,
    ];

    /// <summary>Gets the palette-size cumulative distribution for a square block.</summary>
    /// <param name="context">The square block context.</param>
    /// <returns>The cumulative distribution for sizes two through eight.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<ushort> Size(int context) => SizeProbabilities.Slice(context * SizeSymbols, SizeSymbols);

    /// <summary>Gets all neighboring-index cumulative distributions for a given palette size.</summary>
    /// <param name="colors">The number of palette colors.</param>
    /// <returns>One cumulative distribution per neighbor context.</returns>
    internal static ReadOnlySpan<ushort> Indices(int colors)
    {
        // Each smaller alphabet contributes its size times the number of neighbor contexts.
        return IndexProbabilities.Slice((((colors * (colors - 1)) >> 1) - 1) * Contexts, colors * Contexts);
    }

    /// <summary>Gets the cumulative probability of index zero in a binary palette.</summary>
    /// <param name="context">The neighbor context.</param>
    /// <returns>The cumulative probability of the first symbol.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ushort BinaryIndex(int context) => IndexProbabilities[context * Av1Palette.MinimumColors];
}
