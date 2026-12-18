// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>Reads SVG lists whose number tokens may touch a sign or a decimal point.</summary>
/// <param name="source">The list in SVG number syntax.</param>
internal ref struct SvgNumbers(ReadOnlySpan<char> source)
{
    /// <summary>The unread part of the list.</summary>
    private ReadOnlySpan<char> _source = source.TrimStart();

    /// <summary>Gets a value indicating whether the list has ended.</summary>
    internal readonly bool Finished => _source.IsEmpty;

    /// <summary>Gets a value indicating whether the next token starts with a letter.</summary>
    internal readonly bool AtCommand => !Finished && char.IsAsciiLetter(_source[0]);

    /// <summary>Finds the end of the next signed or fractional number, including its exponent.</summary>
    /// <param name="text">Input starting at a number.</param>
    /// <returns>The number of characters occupied by the token candidate.</returns>
    internal static int NumberLength(ReadOnlySpan<char> text)
    {
        var mantissa = Digits(text, SkipSign(text, 0));
        if (mantissa < text.Length && text[mantissa] == '.')
        {
            mantissa = Digits(text, mantissa + 1);
        }

        return mantissa < text.Length && text[mantissa] is 'e' or 'E'
            ? Digits(text, SkipSign(text, mantissa + 1))
            : mantissa;
    }

    /// <summary>Consumes the next command letter.</summary>
    /// <returns>The letter with its original case.</returns>
    internal char Command()
    {
        var command = _source[0];
        _source = _source[1..].TrimStart();
        return command;
    }

    /// <summary>Reads two adjacent coordinates.</summary>
    /// <returns>The local X and Y coordinate pair.</returns>
    internal Vector2 Point() => new(Read(), Read());

    /// <summary>Reads an arc flag, including flags next to an endpoint coordinate.</summary>
    /// <returns>Whether the flag is one rather than zero.</returns>
    /// <exception cref="InvalidDataException">The next token is not an arc flag.</exception>
    internal bool Flag()
    {
        if (Finished || _source[0] is not ('0' or '1'))
        {
            throw new InvalidDataException("Invalid SVG arc flag.");
        }

        var result = _source[0] == '1';
        Advance(1);
        return result;
    }

    /// <summary>Reads one finite coordinate.</summary>
    /// <returns>The coordinate, parsed without locale-dependent separators.</returns>
    /// <exception cref="InvalidDataException">The next token is not a finite SVG number.</exception>
    internal float Read()
    {
        var length = NumberLength(_source);
        if (length == 0 || !float.TryParse(_source[..length], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !float.IsFinite(value))
        {
            throw new InvalidDataException("Invalid SVG number.");
        }

        Advance(length);
        return value;
    }

    /// <summary>Skips the optional sign of a number.</summary>
    /// <param name="text">The current number text.</param>
    /// <param name="index">The position at which a sign may appear.</param>
    /// <returns>The position following the sign, or the supplied index.</returns>
    private static int SkipSign(ReadOnlySpan<char> text, int index) =>
        index < text.Length && text[index] is '+' or '-' ? index + 1 : index;

    /// <summary>Skips a run of decimal digits.</summary>
    /// <param name="text">The current number text.</param>
    /// <param name="index">The first position to inspect.</param>
    /// <returns>The first position following the digits.</returns>
    private static int Digits(ReadOnlySpan<char> text, int index)
    {
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            index++;
        }

        return index;
    }

    /// <summary>Skips the whitespace and optional separator after a number.</summary>
    /// <param name="length">The length of the consumed token.</param>
    /// <exception cref="InvalidDataException">The number list ends with an extra comma.</exception>
    private void Advance(int length)
    {
        _source = _source[length..].TrimStart();
        if (_source.IsEmpty || _source[0] != ',')
        {
            return;
        }

        _source = _source[1..].TrimStart();
        if (_source.IsEmpty)
        {
            throw new InvalidDataException("Unexpected trailing comma in SVG number list.");
        }
    }
}
