// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Maps quad significance and EMB patterns to the T.814 Annex C context codewords (F.3).</summary>
internal static class Jpeg2000HighThroughputEncodeCodes
{
    /// <summary>The codeword length begins at this bit in an encoder entry.</summary>
    internal const int LengthShift = 7;

    /// <summary>The known EMB bit pattern begins at this bit in an encoder entry.</summary>
    internal const int KnownShift = 10;

    /// <summary>Extracts the little-endian codeword from an encoder entry.</summary>
    internal const int CodewordMask = 0x7F;

    /// <summary>Extracts the codeword length after shifting.</summary>
    internal const int LengthMask = 0x7;

    /// <summary>The number of encoder entries for one quad-row kind: eight contexts, sixteen patterns and sixteen EMB patterns.</summary>
    private const int TableLength = 0x800;

    /// <summary>The number of contexts in each Annex C table.</summary>
    private const int Contexts = 8;

    /// <summary>The number of distinct seven-bit decoder prefixes.</summary>
    private const int Prefixes = 1 << Jpeg2000HighThroughputQuadCodes.PrefixBits;

    /// <summary>The number of four-bit patterns.</summary>
    private const int Patterns = 0x10;

    /// <summary>The encoder entries for the first quad row followed by those for later rows.</summary>
    /// <remarks>Built once from the decoder's expanded Annex C tables so both directions share one transcription.</remarks>
    private static readonly ushort[] Entries = Build();

    /// <summary>Finds the codeword, length and known EMB bits for one quad.</summary>
    /// <param name="initial">Whether the quad lies in the first quad row.</param>
    /// <param name="context">The significance context, 0 through 7.</param>
    /// <param name="significance">The quad significance pattern.</param>
    /// <param name="exponentMaximumBound">The complete EMB pattern from F.4 and F.5.</param>
    /// <returns>The packed entry, or zero when no codeword is required.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Lookup(bool initial, int context, int significance, int exponentMaximumBound) =>
        Entries[(initial ? 0 : TableLength) + (context * Patterns * Patterns) + (significance * Patterns) + exponentMaximumBound];

    /// <summary>Encodes an unsigned exponent residual as the U-VLC prefix, suffix and extension of T.814 Table 3.</summary>
    /// <param name="residual">The positive residual, at most 96.</param>
    /// <returns>The three codeword components.</returns>
    internal static Jpeg2000HighThroughputResidualCode Residual(int residual)
    {
        const int ShortLimit = 2;
        const int MediumLimit = 4;
        const int MediumStart = 3;
        const int LongStart = 5;
        const int ExtendedSuffix = 28;
        const int PrefixLength = 3;
        const int MediumPrefix = 4;
        const int LongSuffixBits = 5;
        const int ExtensionBits = 4;
        const int ExtensionMask = 3;
        if (residual <= ShortLimit)
        {
            return new(residual, residual, 0, 0, 0, 0);
        }

        if (residual <= MediumLimit)
        {
            return new(MediumPrefix, PrefixLength, residual - MediumStart, 1, 0, 0);
        }

        var offset = residual - LongStart;
        if (offset < ExtendedSuffix)
        {
            return new(0, PrefixLength, offset, LongSuffixBits, 0, 0);
        }

        var extended = offset - ExtendedSuffix;
        return new(0, PrefixLength, ExtendedSuffix + (extended & ExtensionMask), LongSuffixBits, extended >> 2, ExtensionBits);
    }

    /// <summary>Inverts both decoder tables, preferring the matching codeword that reveals the most EMB bits (F.3 note 1).</summary>
    /// <returns>The flattened encoder entries.</returns>
    private static ushort[] Build()
    {
        var entries = new ushort[TableLength + TableLength];
        AddTable(entries.AsSpan(0, TableLength), true);
        AddTable(entries.AsSpan(TableLength), false);
        return entries;
    }

    /// <summary>Adds every codeword of one Annex C table.</summary>
    /// <param name="entries">The encoder entries for that quad-row kind.</param>
    /// <param name="initial">Whether this is the first quad row table.</param>
    private static void AddTable(Span<ushort> entries, bool initial)
    {
        for (var context = 0; context < Contexts; context++)
        {
            for (var prefix = 0; prefix < Prefixes; prefix++)
            {
                AddCodeword(entries.Slice(context * Patterns * Patterns, Patterns * Patterns), Jpeg2000HighThroughputQuadCodes.Lookup(initial, context, (uint)prefix), prefix);
            }
        }
    }

    /// <summary>Records one decoded codeword against every complete EMB pattern it can represent.</summary>
    /// <param name="entries">The context's encoder entries.</param>
    /// <param name="decoded">The decoder table entry.</param>
    /// <param name="prefix">A seven-bit prefix that selects this entry.</param>
    private static void AddCodeword(Span<ushort> entries, int decoded, int prefix)
    {
        var length = decoded & Jpeg2000HighThroughputQuadCodes.LengthMask;
        var significance = (decoded >> Jpeg2000HighThroughputQuadCodes.SignificanceShift) & Jpeg2000HighThroughputQuadCodes.QuadMask;
        var residual = (decoded & Jpeg2000HighThroughputQuadCodes.Residual) != 0;
        var known = (decoded >> Jpeg2000HighThroughputQuadCodes.KnownShift) & Jpeg2000HighThroughputQuadCodes.QuadMask;
        var ones = (decoded >> Jpeg2000HighThroughputQuadCodes.OneShift) & Jpeg2000HighThroughputQuadCodes.QuadMask;
        var entry = (ushort)((prefix & ((1 << length) - 1)) | (length << LengthShift) | (known << KnownShift));
        for (var exponentMaximumBound = 0; exponentMaximumBound < Patterns; exponentMaximumBound++)
        {
            // F.3: the residual flag is implied by a nonzero EMB pattern, and the decoder recovers emb AND known.
            if ((exponentMaximumBound & ~significance) != 0 || (exponentMaximumBound != 0) != residual || (exponentMaximumBound & known) != ones)
            {
                continue;
            }

            ref var slot = ref entries[(significance * Patterns) + exponentMaximumBound];
            if (slot == 0 || BitOperations.PopCount((uint)known) > BitOperations.PopCount((uint)(slot >> KnownShift)))
            {
                slot = entry;
            }
        }
    }
}
