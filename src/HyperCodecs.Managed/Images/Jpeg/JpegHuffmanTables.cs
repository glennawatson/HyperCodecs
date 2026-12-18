// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Holds canonical Huffman tables for the active frame.</summary>
/// <param name="ranges">The working canonical code ranges.</param>
/// <param name="symbols">The working symbol storage.</param>
/// <param name="prefixes">The working byte-wide lookup tables.</param>
/// <param name="defined">The mask of currently defined tables.</param>
internal readonly ref struct JpegHuffmanTables(Span<JpegHuffmanRange> ranges, Span<byte> symbols, Span<ushort> prefixes, int defined)
{
    /// <summary>The canonical ranges grouped by table selector.</summary>
    private readonly Span<JpegHuffmanRange> _ranges = ranges;

    /// <summary>The symbols grouped by table selector.</summary>
    private readonly Span<byte> _symbols = symbols;

    /// <summary>The short-code lookup entries grouped by table selector.</summary>
    private readonly Span<ushort> _prefixes = prefixes;

    /// <summary>Gets the mask of currently defined tables.</summary>
    internal int Defined => defined;

    /// <summary>Defines or redefines tables from a DHT payload.</summary>
    /// <param name="segment">The marker payload.</param>
    /// <param name="protectedTables">The mask of container-level tables that the frame cannot redefine.</param>
    /// <returns>The table storage with the updated mask of defined tables.</returns>
    internal JpegHuffmanTables Define(scoped ReadOnlySpan<byte> segment, int protectedTables) =>
        new(_ranges, _symbols, _prefixes, Defined | JpegHuffman.Define(segment, _ranges, _symbols, _prefixes, protectedTables));

    /// <summary>Reads a symbol from a table already resolved by the scan parser.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <param name="table">The table index including the table class.</param>
    /// <returns>The decoded symbol.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ReadSymbol(scoped ref JpegEntropyBits bits, int table)
    {
        var prefix = bits.PeekByte();
        if (prefix >= 0)
        {
            var entry = _prefixes[(table * JpegHuffman.PrefixEntries) + prefix];
            if (entry != 0)
            {
                bits.Skip(entry >> JpegEntropyBits.ByteBits);
                return (byte)entry;
            }
        }

        return JpegHuffman.ReadSlow(
            ref bits,
            _ranges.Slice(table * JpegHuffman.CodeLengths, JpegHuffman.CodeLengths),
            _symbols.Slice(table * JpegHuffman.SymbolsPerTable, JpegHuffman.SymbolsPerTable),
            prefix);
    }
}
