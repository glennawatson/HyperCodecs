// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Applies standard table selectors and consumes custom tables in reference order.</summary>
/// <param name="tables">The decoded custom tables in the segment reference order.</param>
internal ref struct HuffmanTableSelection(ReadOnlySpan<HuffmanTable> tables)
{
    /// <summary>The two-bit field value selecting the next custom table.</summary>
    internal const int Custom = 3;

    /// <summary>The custom tables available to this segment.</summary>
    private readonly ReadOnlySpan<HuffmanTable> _tables = tables;

    /// <summary>The index of the next referred-to custom table.</summary>
    private int _next;

    /// <summary>Selects a standard table or the next custom table and checks out-of-band support.</summary>
    /// <param name="selector">The decoded two-bit selector.</param>
    /// <param name="first">The standard table for selector zero.</param>
    /// <param name="second">The standard table for selector one, if that selector is allowed.</param>
    /// <param name="third">The standard table for selector two, if that selector is allowed.</param>
    /// <param name="outOfBand">Whether this field needs an out-of-band code.</param>
    /// <returns>The selected table.</returns>
    /// <exception cref="InvalidDataException">The selected table is absent, reserved or has the wrong out-of-band support.</exception>
    internal HuffmanTable Select(int selector, in HuffmanTable first, HuffmanTable? second, HuffmanTable? third, bool outOfBand)
    {
        const int Third = 2;
        var table = selector switch
        {
            0 => first,
            1 => second,
            Third => third,
            Custom => Take(),
            _ => null,
        };
        if (table is not { } selected || selected.HasOutOfBand != outOfBand)
        {
            throw new InvalidDataException("The JBIG2 Huffman table selection is invalid for this field.");
        }

        return selected;
    }

    /// <summary>Checks that there are no unused custom table references.</summary>
    /// <exception cref="InvalidDataException">The segment refers to more custom tables than its selectors use.</exception>
    internal readonly void VerifyComplete()
    {
        if (_next != _tables.Length)
        {
            throw new InvalidDataException("The JBIG2 segment refers to unused Huffman tables.");
        }
    }

    /// <summary>Reads the next custom table when present.</summary>
    /// <returns>The referred-to custom table, or null if it is missing.</returns>
    private HuffmanTable? Take()
    {
        if (_next == _tables.Length)
        {
            return null;
        }

        var table = _tables[_next];
        _next++;
        return table;
    }
}
