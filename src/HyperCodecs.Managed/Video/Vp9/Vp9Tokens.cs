// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>Decodes the VP9 sections 6.4.24 and 9.3 coefficients needed by lossless 4x4 transforms.</summary>
internal static class Vp9Tokens
{
    /// <summary>The number of rows and columns in a lossless transform.</summary>
    internal const int Side = 4;

    /// <summary>The number of coefficients in a lossless transform.</summary>
    internal const int Count = Side * Side;

    /// <summary>The first token whose magnitude has extra bits.</summary>
    private const int FirstCategory = 5;

    /// <summary>The number of direct probabilities in each coefficient context.</summary>
    private const int Nodes = 3;

    /// <summary>The full number of energy contexts for an AC band.</summary>
    private const int Contexts = 6;

    /// <summary>The number of neighbor contexts for the DC band.</summary>
    private const int AverageContexts = 3;

    /// <summary>The number of model probabilities in one Pareto row.</summary>
    private const int ParetoWidth = 8;

    /// <summary>The initial branch index after excluding the zero and one tokens.</summary>
    private const int CategoryTreeStart = 4;

    /// <summary>The lossless quantizer for every coefficient.</summary>
    private const int LosslessQuantizer = 4;

    /// <summary>Gets the reference scan for a lossless transform.</summary>
    private static ReadOnlySpan<byte> Scan => [0x00, 0x04, 0x01, 0x05, 0x08, 0x02, 0x0C, 0x09, 0x03, 0x06, 0x0D, 0x0A, 0x07, 0x0E, 0x0B, 0x0F];

    /// <summary>Gets the probability band by scan position.</summary>
    private static ReadOnlySpan<byte> Bands => [0x00, 0x01, 0x01, 0x02, 0x02, 0x02, 0x03, 0x03, 0x03, 0x03, 0x04, 0x04, 0x04, 0x05, 0x05, 0x05];

    /// <summary>Gets the energy class used by the next coefficients.</summary>
    private static ReadOnlySpan<byte> Energies => [0x00, 0x01, 0x02, 0x03, 0x03, 0x04, 0x04, 0x05, 0x05, 0x05, 0x05];

    /// <summary>Gets the tree containing the token branches beyond zero and one.</summary>
    private static ReadOnlySpan<sbyte> Categories => [0x06, 0x0A, -0x02, 0x08, -0x03, -0x04, 0x0C, 0x0E, -0x05, -0x06, 0x10, 0x12, -0x07, -0x08, -0x09, -0x0A];

    /// <summary>Gets each category magnitude before the extra bits are added.</summary>
    private static ReadOnlySpan<byte> CategoryBases => [0x05, 0x07, 0x0B, 0x13, 0x23, 0x43];

    /// <summary>Gets the start of each category's extra-bit probabilities.</summary>
    private static ReadOnlySpan<byte> CategoryOffsets => [0x00, 0x01, 0x03, 0x06, 0x0A, 0x0F, 0x1D];

    /// <summary>Gets the concatenated extra-bit probabilities for categories one through six.</summary>
    private static ReadOnlySpan<byte> Extra =>
    [
        0x9F,
        0xA5, 0x91,
        0xAD, 0x94, 0x8C,
        0xB0, 0x9B, 0x8C, 0x87,
        0xB4, 0x9D, 0x8D, 0x86, 0x82,
        0xFE, 0xFE, 0xFE, 0xFC, 0xF9, 0xF3, 0xE6, 0xC4, 0xB1, 0x99, 0x8C, 0x85, 0x82, 0x81,
    ];

    /// <summary>Reads a lossless block in scan order and writes its dequantized coefficients.</summary>
    /// <param name="reader">The bounded tile decoder.</param>
    /// <param name="probabilities">The intra model for the selected plane group.</param>
    /// <param name="initialContext">Neighboring nonzero flags summed for the DC context.</param>
    /// <param name="coefficients">Receives the decoded coefficients in raster order.</param>
    /// <returns>Whether the coded block has any positions before its end token.</returns>
    internal static bool Read(scoped ref Vp9BoolReader reader, scoped ReadOnlySpan<byte> probabilities, int initialContext, scoped Span<int> coefficients)
    {
        Span<byte> cache = stackalloc byte[Count];
        var checkEnd = true;
        var index = 0;
        for (; index < Count; index++)
        {
            var position = Scan[index];
            var context = index == 0 ? initialContext : CoefficientContext(position, cache);
            var model = probabilities[ModelOffset(Bands[index], context)..];
            if (checkEnd && !reader.Read(model[0]))
            {
                break;
            }

            var token = ReadToken(ref reader, model);
            cache[position] = Energies[token];
            checkEnd = token != 0;
            coefficients[position] = checkEnd ? ReadValue(ref reader, token) : 0;
        }

        for (var end = index; end < Count; end++)
        {
            coefficients[Scan[end]] = 0;
        }

        return index != 0;
    }

    /// <summary>Decodes the signed dequantized value represented by a nonzero token.</summary>
    /// <param name="reader">The bounded tile decoder.</param>
    /// <param name="token">The nonzero token classification.</param>
    /// <returns>The signed coefficient scaled for the inverse transform.</returns>
    /// <exception cref="InvalidDataException">The dequantized coefficient exceeds the supported precision.</exception>
    internal static int ReadValue(ref Vp9BoolReader reader, int token)
    {
        var value = token;
        if (token >= FirstCategory)
        {
            var category = token - FirstCategory;
            var extra = 0;
            foreach (var probability in Extra[CategoryOffsets[category]..CategoryOffsets[category + 1]])
            {
                extra = (extra << 1) | (reader.Read(probability) ? 1 : 0);
            }

            value = CategoryBases[category] + extra;
        }

        value *= LosslessQuantizer;
        var signed = reader.ReadBit() ? -value : value;

        // One unsigned comparison covers both ends of the 16-bit range.
        if ((uint)(signed - short.MinValue) > ushort.MaxValue)
        {
            throw new InvalidDataException("A VP9 coefficient exceeds the profile-0 reconstruction range.");
        }

        return signed;
    }

    /// <summary>Combines the already decoded neighboring energy classes.</summary>
    /// <param name="position">The non-DC coefficient index.</param>
    /// <param name="cache">The decoded coefficient energy classes.</param>
    /// <returns>The context for the next symbol.</returns>
    private static int CoefficientContext(int position, ReadOnlySpan<byte> cache)
    {
        var above = position < Side ? position - 1 : position - Side;
        var left = position % Side == 0 ? above : position - 1;
        return (1 + cache[above] + cache[left]) >> 1;
    }

    /// <summary>Finds the direct contexts of the selected band and energy class.</summary>
    /// <param name="band">The coefficient band.</param>
    /// <param name="context">The energy context.</param>
    /// <returns>The offset of the end, zero, and one probabilities.</returns>
    private static int ModelOffset(int band, int context) =>
        ((band == 0 ? 0 : AverageContexts + ((band - 1) * Contexts)) + context) * Nodes;

    /// <summary>Decodes a token after reaching a coded coefficient position.</summary>
    /// <param name="reader">The bounded tile decoder.</param>
    /// <param name="model">The coefficient model at the current position.</param>
    /// <returns>The decoded token classification.</returns>
    private static int ReadToken(scoped ref Vp9BoolReader reader, scoped ReadOnlySpan<byte> model)
    {
        if (!reader.Read(model[1]))
        {
            return 0;
        }

        var one = model[Nodes - 1];
        if (!reader.Read(one))
        {
            return 1;
        }

        var row = ((one - 1) >> 1) * ParetoWidth;
        var interpolate = (one & 1) == 0;
        var table = Vp9CoefficientTables.Pareto;
        var node = CategoryTreeStart;
        do
        {
            var offset = row + ((node - CategoryTreeStart) >> 1);
            var probability = interpolate ? (table[offset] + table[offset + ParetoWidth]) >> 1 : table[offset];
            node = Categories[node - CategoryTreeStart + (reader.Read(probability) ? 1 : 0)];
        }
        while (node > 0);

        return -node;
    }
}
