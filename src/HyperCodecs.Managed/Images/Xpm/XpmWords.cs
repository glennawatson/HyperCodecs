// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;

namespace HyperCodecs.Images.Xpm;

/// <summary>Reads space-delimited fields without changing pixel symbols.</summary>
internal static class XpmWords
{
    /// <summary>Returns the next field and advances past it.</summary>
    /// <param name="source">The input fields.</param>
    /// <returns>The field, or an empty span at the end.</returns>
    internal static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> source)
    {
        source = TrimStart(source);
        var end = source.IndexOfAny((byte)' ', (byte)'\t');
        if (end < 0)
        {
            end = source.Length;
        }

        var word = source[..end];
        source = source[end..];
        return word;
    }

    /// <summary>Removes leading spaces and tabs from a field list.</summary>
    /// <param name="source">The input fields.</param>
    /// <returns>The input following the leading whitespace.</returns>
    internal static ReadOnlySpan<byte> TrimStart(ReadOnlySpan<byte> source)
    {
        var offset = 0;
        while (offset < source.Length && source[offset] is (byte)' ' or (byte)'\t')
        {
            offset++;
        }

        return source[offset..];
    }

    /// <summary>Reads an unsigned decimal field that fits into an integer.</summary>
    /// <param name="word">The decimal digits.</param>
    /// <returns>The numeric value.</returns>
    /// <exception cref="InvalidDataException">The field is not an unsigned integer.</exception>
    internal static int Number(ReadOnlySpan<byte> word) =>
        int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && !word.Contains((byte)0)
            ? number
            : throw new InvalidDataException("An XPM header field is not an unsigned integer.");
}
