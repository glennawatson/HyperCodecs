// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Deflate;

/// <summary>The fixed literal and distance tables from RFC 1951 §3.2.6.</summary>
internal static class FixedDeflateCodes
{
    /// <summary>The width of the fixed literal lookup.</summary>
    private const int LiteralBits = 9;

    /// <summary>The code width of every fixed distance symbol.</summary>
    private const int DistanceBits = 5;

    /// <summary>The immutable direct lookup of fixed literal/length prefixes.</summary>
    private static readonly ushort[] LiteralLookup = BuildLiterals();

    /// <summary>The immutable direct lookup of fixed distance prefixes.</summary>
    private static readonly ushort[] DistanceLookup = BuildDistances();

    /// <summary>Gets the fixed literal/length codebook.</summary>
    internal static DeflateCodeBook Literals => new(LiteralLookup, LiteralBits, [], []);

    /// <summary>Gets the fixed distance codebook.</summary>
    internal static DeflateCodeBook Distances => new(DistanceLookup, DistanceBits, [], []);

    /// <summary>Builds the four successive canonical ranges of fixed literal/length codes.</summary>
    /// <returns>The direct lookup shared by all fixed blocks.</returns>
    private static ushort[] BuildLiterals()
    {
        const int OrdinaryBits = 8;
        const int ShortBits = 7;
        const int FirstLongLiteral = 144;
        const int FirstLength = 256;
        const int FirstFinalLength = 280;
        const int SymbolCount = 288;
        const int FirstLiteralCode = 0x30;
        const int FirstLongLiteralCode = 0x190;
        const int FirstFinalLengthCode = 0xC0;
        var table = new ushort[1 << LiteralBits];
        FillRange(table, 0, FirstLongLiteral, OrdinaryBits, FirstLiteralCode);
        FillRange(table, FirstLongLiteral, FirstLength, LiteralBits, FirstLongLiteralCode);
        FillRange(table, FirstLength, FirstFinalLength, ShortBits, 0);
        FillRange(table, FirstFinalLength, SymbolCount, OrdinaryBits, FirstFinalLengthCode);
        return table;
    }

    /// <summary>Builds the five-bit fixed distance table.</summary>
    /// <returns>The direct lookup shared by all fixed blocks.</returns>
    private static ushort[] BuildDistances()
    {
        var table = new ushort[1 << DistanceBits];
        FillRange(table, 0, table.Length, DistanceBits, 0);
        return table;
    }

    /// <summary>Fills a run of fixed canonical codes of the same length.</summary>
    /// <param name="table">The caller's table.</param>
    /// <param name="start">The first symbol.</param>
    /// <param name="end">The first symbol outside the range.</param>
    /// <param name="bits">The shared code length.</param>
    /// <param name="code">The code for the first symbol.</param>
    private static void FillRange(Span<ushort> table, int start, int end, int bits, int code)
    {
        for (var symbol = start; symbol < end; symbol++, code++)
        {
            DeflateHuffman.Fill(table, code, bits, symbol);
        }
    }
}
