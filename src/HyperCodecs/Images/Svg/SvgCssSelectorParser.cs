// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;

namespace HyperCodecs.Images.Svg;

/// <summary>Parses supported CSS compound selectors without adding a document tree.</summary>
internal static class SvgCssSelectorParser
{
    /// <summary>The maximum digit count of one CSS code-point escape.</summary>
    private const int EscapeDigits = 6;

    /// <summary>The base of hexadecimal CSS escapes.</summary>
    private const int HexBase = 16;

    /// <summary>Parses one selector group member, returning null for unsupported syntax.</summary>
    /// <param name="text">The selector without its following comma or rule block.</param>
    /// <returns>The compiled selector.</returns>
    internal static SvgCssSelector? Read(ReadOnlySpan<char> text)
    {
        var index = 0;
        _ = SvgCssSyntax.SkipTrivia(text, ref index);
        var parts = new List<SvgCssSelectorPart>();
        var weight = default(SvgCssSpecificity);
        var direct = false;
        while (index < text.Length && TryCompound(text, ref index, ref weight, direct, out var part, out var spaced))
        {
            parts.Add(part);
            if (index == text.Length)
            {
                return new([.. parts], weight);
            }

            direct = text[index] == '>';
            if (direct)
            {
                index++;
                _ = SvgCssSyntax.SkipTrivia(text, ref index);
            }
            else if (!spaced)
            {
                break;
            }
        }

        return null;
    }

    /// <summary>Reads a name token, decoding CSS escapes only when present.</summary>
    /// <param name="text">The complete selector.</param>
    /// <param name="index">The beginning of the identifier.</param>
    /// <returns>The identifier, or null for a missing or malformed name.</returns>
    internal static string? ReadName(ReadOnlySpan<char> text, ref int index)
    {
        var start = index;
        while (index < text.Length && IsNameCharacter(text[index]))
        {
            index++;
        }

        if (index < text.Length && text[index] == '\\')
        {
            return ReadEscapedName(text, start, ref index);
        }

        return index == start ? null : text[start..index].ToString();
    }

    /// <summary>Checks whether the following text can begin a CSS identifier.</summary>
    /// <param name="text">The remaining text.</param>
    /// <returns>True when an identifier can start here.</returns>
    internal static bool StartsIdentifier(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        return text[0] != '-'
            ? IsNameStart(text[0]) || text[0] == '\\'
            : text.Length > 1 && (IsNameStart(text[1]) || text[1] is '-' or '\\');
    }

    /// <summary>Reads an optional type and the following simple selector conditions.</summary>
    /// <param name="text">The selector text.</param>
    /// <param name="index">The cursor on the first character of the compound.</param>
    /// <param name="weight">The cumulative specificity.</param>
    /// <param name="direct">Whether the preceding compound is a direct parent.</param>
    /// <param name="part">The compiled compound.</param>
    /// <param name="spaced">Whether whitespace separated it from the next token.</param>
    /// <returns>True when at least one supported condition was read.</returns>
    private static bool TryCompound(
        ReadOnlySpan<char> text,
        ref int index,
        ref SvgCssSpecificity weight,
        bool direct,
        out SvgCssSelectorPart part,
        out bool spaced)
    {
        var start = index;
        Compound parsed = default;
        parsed.ReadType(text, ref index, ref weight);
        while (!(spaced = SvgCssSyntax.SkipTrivia(text, ref index)) && index < text.Length && text[index] is '#' or '.' or ':')
        {
            if (parsed.ReadSimple(text, ref index, ref weight))
            {
                continue;
            }

            part = default;
            return false;
        }

        part = parsed.Finish(direct);
        return index != start && parsed.HasCondition;
    }

    /// <summary>Decodes a name containing hexadecimal or literal CSS escapes.</summary>
    /// <param name="text">The complete selector.</param>
    /// <param name="start">The beginning of the name's plain prefix.</param>
    /// <param name="index">The first escape.</param>
    /// <returns>The decoded identifier, or null for an invalid escape.</returns>
    private static string? ReadEscapedName(ReadOnlySpan<char> text, int start, ref int index)
    {
        var name = new StringBuilder();
        _ = name.Append(text[start..index]);
        while (index < text.Length)
        {
            var current = text[index];
            if (current == '\\')
            {
                index++;
                if (!TryEscape(text, ref index, name))
                {
                    return null;
                }
            }
            else if (IsNameCharacter(current))
            {
                _ = name.Append(current);
                index++;
            }
            else
            {
                break;
            }
        }

        return name.ToString();
    }

    /// <summary>Appends one CSS escape and consumes its optional whitespace terminator.</summary>
    /// <param name="text">The complete selector.</param>
    /// <param name="index">The character after the backslash.</param>
    /// <param name="name">The decoded identifier.</param>
    /// <returns>False for a dangling escape or an escaped line break.</returns>
    private static bool TryEscape(ReadOnlySpan<char> text, ref int index, StringBuilder name)
    {
        if (index == text.Length || text[index] is '\r' or '\n' or '\f')
        {
            return false;
        }

        var start = index;
        var scalar = ReadHexEscape(text, ref index);
        if (index == start)
        {
            _ = name.Append(text[index]);
            index++;
            return true;
        }

        EndEscape(text, ref index);
        _ = name.Append(scalar != 0 && Rune.IsValid(scalar) ? char.ConvertFromUtf32(scalar) : "\uFFFD");
        return true;
    }

    /// <summary>Accumulates up to six hexadecimal escape digits.</summary>
    /// <param name="text">The complete input text.</param>
    /// <param name="index">The beginning of the hexadecimal value.</param>
    /// <returns>The decoded integer, zero if no digits occurred.</returns>
    private static int ReadHexEscape(ReadOnlySpan<char> text, ref int index)
    {
        var end = Math.Min(text.Length, index + EscapeDigits);
        var scalar = 0;
        while (index < end)
        {
            var digit = Hex(text[index]);
            if (digit < 0)
            {
                break;
            }

            scalar = (scalar * HexBase) + digit;
            index++;
        }

        return scalar;
    }

    /// <summary>Consumes a hexadecimal escape's optional whitespace, including CRLF.</summary>
    /// <param name="text">The selector text.</param>
    /// <param name="index">The first character after the escape digits.</param>
    private static void EndEscape(ReadOnlySpan<char> text, ref int index)
    {
        if (index == text.Length || !SvgCssSyntax.IsSpace(text[index]))
        {
            return;
        }

        var carriageReturn = text[index] == '\r';
        index++;
        if (carriageReturn && index < text.Length && text[index] == '\n')
        {
            index++;
        }
    }

    /// <summary>Converts an ASCII hexadecimal digit.</summary>
    /// <param name="value">The proposed digit.</param>
    /// <returns>The digit value or -1.</returns>
    private static int Hex(char value)
    {
        const int FirstLetter = 10;
        return value switch
        {
            >= '0' and <= '9' => value - '0',
            >= 'a' and <= 'f' => value - 'a' + FirstLetter,
            >= 'A' and <= 'F' => value - 'A' + FirstLetter,
            _ => -1,
        };
    }

    /// <summary>Recognizes a name character from CSS Syntax.</summary>
    /// <param name="value">The proposed character.</param>
    /// <returns>True for identifier characters other than escape initiators.</returns>
    private static bool IsNameCharacter(char value) => IsNameStart(value) || value == '-' || char.IsAsciiDigit(value);

    /// <summary>Recognizes a name-start character from CSS Syntax.</summary>
    /// <param name="value">The proposed character.</param>
    /// <returns>True when the character can begin an unescaped name.</returns>
    private static bool IsNameStart(char value) => value == '_' || char.IsAsciiLetter(value) || !char.IsAscii(value);

    /// <summary>Accumulates the conditions of one selector compound.</summary>
    private struct Compound
    {
        /// <summary>The optional case-sensitive type selector.</summary>
        private string? _name;

        /// <summary>The optional case-sensitive identifier.</summary>
        private string? _identifier;

        /// <summary>The classes required by this compound.</summary>
        private List<string>? _classes;

        /// <summary>Whether the candidate must be the document root.</summary>
        private bool _root;

        /// <summary>Whether a universal type selector was supplied.</summary>
        private bool _universal;

        /// <summary>Gets whether the compound contains at least one selector.</summary>
        internal readonly bool HasCondition => _universal || _name is not null || _identifier is not null || _classes is not null || _root;

        /// <summary>Reads an optional type or universal token.</summary>
        /// <param name="text">The complete selector.</param>
        /// <param name="index">The next token position.</param>
        /// <param name="weight">The cumulative specificity.</param>
        internal void ReadType(ReadOnlySpan<char> text, ref int index, ref SvgCssSpecificity weight)
        {
            if (text[index] == '*')
            {
                _universal = true;
                index++;
            }
            else if (StartsIdentifier(text[index..]))
            {
                _name = ReadName(text, ref index);
                weight = weight with { Types = weight.Types + 1 };
            }
        }

        /// <summary>Reads an identifier, class or root pseudo-class.</summary>
        /// <param name="text">The complete selector.</param>
        /// <param name="index">The simple selector's punctuation.</param>
        /// <param name="weight">The cumulative specificity.</param>
        /// <returns>Whether the token is supported and syntactically valid.</returns>
        internal bool ReadSimple(ReadOnlySpan<char> text, ref int index, ref SvgCssSpecificity weight)
        {
            var kind = text[index];
            index++;
            if (!StartsIdentifier(text[index..]) || ReadName(text, ref index) is not { } name)
            {
                return false;
            }

            switch (kind)
            {
                case '#':
                {
                    if (_identifier is not null && _identifier != name)
                    {
                        // The compound is legal but no XML element has both of these identifiers.
                        _identifier = string.Empty;
                    }
                    else
                    {
                        _identifier = name;
                    }

                    weight = weight with { Identifiers = weight.Identifiers + 1 };
                    return true;
                }

                case '.':
                {
                    (_classes ??= []).Add(name);
                    break;
                }

                default:
                {
                    if (!name.Equals("root", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }

                    _root = true;
                    break;
                }
            }

            weight = weight with { Classes = weight.Classes + 1 };
            return true;
        }

        /// <summary>Builds the compiled condition record.</summary>
        /// <param name="direct">Whether the preceding compound must match the immediate parent.</param>
        /// <returns>The completed compound.</returns>
        internal readonly SvgCssSelectorPart Finish(bool direct) => new(_name, _identifier, _classes is null ? [] : [.. _classes], _root, direct);
    }
}
