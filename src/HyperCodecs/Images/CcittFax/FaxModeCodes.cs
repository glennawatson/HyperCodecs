// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Decodes the two-dimensional modes shared by T.4 and T.6.</summary>
internal static class FaxModeCodes
{
    /// <summary>The code that introduces two independent run lengths.</summary>
    internal const int Horizontal = 4;

    /// <summary>The code that skips a run on the reference line without changing color.</summary>
    internal const int Pass = 5;

    /// <summary>The extension code for uncompressed samples.</summary>
    internal const int Literal = 6;

    /// <summary>The largest displacement represented by a vertical code.</summary>
    internal const int MaximumVerticalOffset = 3;

    /// <summary>The T.6 pass code preceded by its length marker.</summary>
    internal const ushort PassCode = 0b1_0001;

    /// <summary>The T.6 horizontal code preceded by its length marker.</summary>
    internal const ushort HorizontalCode = 0b1001;

    /// <summary>The longest two-dimensional mode code prefix.</summary>
    private const int LookupWidth = 7;

    /// <summary>The two-dimensional mode by seven-bit prefix.</summary>
    private static readonly ushort[] Lookup = CreateLookup();

    /// <summary>Gets the marked T.6 Table 1 vertical codes from displacement minus three through plus three.</summary>
    private static ReadOnlySpan<ushort> VerticalCodes =>
    [
        0b1000_0010, 0b100_0010, 0b1010, 0b11, 0b1011, 0b100_0011, 0b1000_0011,
    ];

    /// <summary>Gets the marked code for a vertical displacement.</summary>
    /// <param name="offset">The signed distance from the reference change to the coding change.</param>
    /// <returns>The code with the leading length marker.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ushort GetVerticalCode(int offset) => VerticalCodes[offset + MaximumVerticalOffset];

    /// <summary>Reads a vertical offset, pass, horizontal, or uncompressed mode.</summary>
    /// <param name="bits">The bit reader at the mode prefix.</param>
    /// <param name="mode">Receives a signed vertical displacement or another mode constant.</param>
    /// <returns>The result of reading the mode code.</returns>
    internal static FaxReadError TryRead(ref FaxBits bits, out int mode)
    {
        mode = 0;
        var entry = Lookup[bits.Peek(LookupWidth)];
        if (entry == 0)
        {
            return FaxReadError.InvalidMode;
        }

        if (!bits.TrySkip(FaxPrefixLookup.GetWidth(entry)))
        {
            return FaxReadError.EndOfInput;
        }

        mode = FaxPrefixLookup.GetValue(entry) - MaximumVerticalOffset;
        return mode == Literal ? TryReadExtension(ref bits) : FaxReadError.None;
    }

    /// <summary>Expands the mode codewords in T.6 Table 1.</summary>
    /// <returns>The lookup of two-dimensional modes.</returns>
    private static ushort[] CreateLookup()
    {
        var table = new ushort[1 << LookupWidth];
        for (var index = 0; index < VerticalCodes.Length; index++)
        {
            FaxPrefixLookup.Add(table, VerticalCodes[index], index);
        }

        FaxPrefixLookup.Add(table, HorizontalCode, MaximumVerticalOffset + Horizontal);
        FaxPrefixLookup.Add(table, PassCode, MaximumVerticalOffset + Pass);
        FaxPrefixLookup.Add(table, 0b1000_0001, MaximumVerticalOffset + Literal);
        return table;
    }

    /// <summary>Reads the extension subcode.</summary>
    /// <param name="bits">The reader immediately after the extension prefix.</param>
    /// <returns>The result of validating the uncompressed sample mode.</returns>
    private static FaxReadError TryReadExtension(ref FaxBits bits)
    {
        const int literalExtension = 0b111;
        const int extensionWidth = 3;
        var extension = bits.Peek(extensionWidth);
        if (!bits.TrySkip(extensionWidth))
        {
            return FaxReadError.EndOfInput;
        }

        return extension == literalExtension ? FaxReadError.None : FaxReadError.InvalidExtension;
    }
}
