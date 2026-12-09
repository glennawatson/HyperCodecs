// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>The adaptive probabilities and scan order of one VP6 stream, which carry from picture to picture until a key picture.</summary>
internal sealed class Vp6Model
{
    /// <summary>The number of planes with separate coefficient probabilities: luma and chroma.</summary>
    internal const int PlaneTypes = 2;

    /// <summary>The number of vector components.</summary>
    internal const int Components = 2;

    /// <summary>The statistics kept per mode: "same mode" then "different mode".</summary>
    internal const int StatisticsPerMode = 2;

    /// <summary>Gets the band each zigzag position belongs to, which defines the scan order.</summary>
    internal byte[] CoefficientBands { get; } = new byte[Vp6Tables.BlockSize];

    /// <summary>Gets the zigzag position of each coded coefficient index.</summary>
    internal byte[] IndexToPosition { get; } = new byte[Vp6Tables.BlockSize];

    /// <summary>Gets the inverse transform choice for a block whose last coded index is the array index.</summary>
    internal byte[] TransformChoice { get; } = new byte[Vp6Tables.BlockSize];

    /// <summary>Gets the probability that a vector component is short, for x and y.</summary>
    internal byte[] ShortVector { get; } = new byte[Components];

    /// <summary>Gets the probability that a vector component is positive, for x and y.</summary>
    internal byte[] VectorSign { get; } = new byte[Components];

    /// <summary>Gets the short vector tree probabilities, seven for x then seven for y.</summary>
    internal byte[] ShortVectorTree { get; } = new byte[Components * Vp6Tables.ShortVectorNodeCount];

    /// <summary>Gets the long vector bit probabilities, eight for x then eight for y.</summary>
    internal byte[] LongVectorBits { get; } = new byte[Components * Vp6Tables.LongVectorBitCount];

    /// <summary>Gets the first-coefficient token probabilities, eleven for luma then eleven for chroma.</summary>
    internal byte[] FirstCoefficient { get; } = new byte[PlaneTypes * Vp6Tables.TokenNodeCount];

    /// <summary>Gets the first five first-coefficient probabilities adjusted for each neighbour context, by plane and context.</summary>
    internal byte[] FirstCoefficientContext { get; } = new byte[PlaneTypes * Vp6Tables.PreviousValueContextCount * Vp6Tables.FirstCoefficientContextNodeCount];

    /// <summary>Gets the later-coefficient token probabilities by plane, previous value, band and node.</summary>
    internal byte[] LaterCoefficient { get; } = new byte[PlaneTypes * Vp6Tables.PreviousValueContextCount * Vp6Tables.BandCount * Vp6Tables.TokenNodeCount];

    /// <summary>Gets the zero-run probabilities, fourteen per band.</summary>
    internal byte[] ZeroRun { get; } = new byte[PlaneTypes * Vp6Tables.ZeroRunNodeCount];

    /// <summary>Gets the mode statistics: for each mode context and mode, the weights for "same mode" and "different mode".</summary>
    internal byte[] ModeStatistics { get; } = new byte[Vp6Tables.ModeContextCount * Vp6Tables.ModeCount * StatisticsPerMode];

    /// <summary>Gets the mode probabilities by mode context and previous mode.</summary>
    internal byte[] ModeProbabilities { get; } = new byte[Vp6Tables.ModeContextCount * Vp6Tables.ModeCount * Vp6Tables.ModeProbabilityCount];

    /// <summary>Gets the Huffman tables for the first coefficient, per plane type.</summary>
    internal Vp6HuffmanTree[] FirstCoefficientCodes { get; } = [new(Vp6Tables.TokenCount), new(Vp6Tables.TokenCount)];

    /// <summary>Gets the Huffman tables for zero runs, per run band.</summary>
    internal Vp6HuffmanTree[] ZeroRunCodes { get; } = [new(Vp6Tables.ZeroRunSymbolCount), new(Vp6Tables.ZeroRunSymbolCount)];

    /// <summary>Gets the Huffman tables for later coefficients by plane, previous value and Huffman band.</summary>
    internal Vp6HuffmanTree[] LaterCoefficientCodes { get; } = CreateTrees(PlaneTypes * Vp6Tables.PreviousValueContextCount * Vp6Tables.HuffmanBandCount, Vp6Tables.TokenCount);

    /// <summary>Gets the offset of a later-coefficient probability set.</summary>
    /// <param name="planeType">Zero for luma, one for chroma.</param>
    /// <param name="previousValue">The previous-coefficient context.</param>
    /// <param name="band">The coefficient band.</param>
    /// <returns>The offset of the eleven node probabilities.</returns>
    internal static int LaterOffset(int planeType, int previousValue, int band) =>
        ((((planeType * Vp6Tables.PreviousValueContextCount) + previousValue) * Vp6Tables.BandCount) + band) * Vp6Tables.TokenNodeCount;

    /// <summary>Gets the index of a later-coefficient Huffman table.</summary>
    /// <param name="planeType">Zero for luma, one for chroma.</param>
    /// <param name="previousValue">The previous-coefficient context.</param>
    /// <param name="band">The Huffman band, from 0 to 3.</param>
    /// <returns>The table index.</returns>
    internal static int LaterCodeIndex(int planeType, int previousValue, int band) =>
        (((planeType * Vp6Tables.PreviousValueContextCount) + previousValue) * Vp6Tables.HuffmanBandCount) + band;

    /// <summary>Creates empty Huffman tables.</summary>
    /// <param name="count">The number of tables.</param>
    /// <param name="symbols">The symbols in each table.</param>
    /// <returns>The tables.</returns>
    private static Vp6HuffmanTree[] CreateTrees(int count, int symbols)
    {
        var trees = new Vp6HuffmanTree[count];
        for (var index = 0; index < count; index++)
        {
            trees[index] = new(symbols);
        }

        return trees;
    }
}
