// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;

namespace HyperCodecs.Images.Svg;

/// <summary>Scans CSS delimiters only outside comments, strings and nested components.</summary>
internal static class SvgCssSyntax
{
    /// <summary>Skips CSS whitespace and comments without treating a comment alone as a combinator.</summary>
    /// <param name="text">The input CSS.</param>
    /// <param name="index">The next unread character.</param>
    /// <returns>Whether any whitespace occurred outside comments.</returns>
    internal static bool SkipTrivia(ReadOnlySpan<char> text, ref int index)
    {
        var whitespace = false;
        while (index < text.Length)
        {
            if (IsSpace(text[index]))
            {
                whitespace = true;
                index++;
            }
            else if (!TrySkipComment(text, ref index))
            {
                break;
            }
        }

        return whitespace;
    }

    /// <summary>Finds the next requested delimiter at the current component depth.</summary>
    /// <param name="source">The remaining CSS text.</param>
    /// <param name="delimiters">The top-level delimiters to stop at.</param>
    /// <returns>The delimiter offset, or the input length if none remains.</returns>
    internal static int Boundary(ReadOnlySpan<char> source, ReadOnlySpan<char> delimiters)
    {
        var nesting = 0;
        for (var index = 0; index < source.Length;)
        {
            if (TrySkipComment(source, ref index))
            {
                continue;
            }

            var next = source[index];
            if (nesting == 0 && delimiters.Contains(next))
            {
                return index;
            }

            ReadComponent(source, next, ref index, ref nesting);
        }

        return source.Length;
    }

    /// <summary>Replaces comments with spacing so separate value tokens cannot fuse.</summary>
    /// <param name="value">The declaration value outside its terminator.</param>
    /// <returns>The value without comments.</returns>
    internal static ReadOnlyMemory<char> WithoutComments(ReadOnlyMemory<char> value)
    {
        if (!value.Span.Contains("/*", StringComparison.Ordinal))
        {
            return value;
        }

        var output = new StringBuilder(value.Length);
        var source = value.Span;
        for (var index = 0; index < source.Length;)
        {
            var start = index;
            if (TrySkipComment(source, ref index))
            {
                _ = output.Append(' ');
                continue;
            }

            SkipLiteral(source, source[index], ref index);
            _ = output.Append(source[start..index]);
        }

        return output.ToString().AsMemory();
    }

    /// <summary>Identifies CSS whitespace, which is also the separator set for class names.</summary>
    /// <param name="value">The character to classify.</param>
    /// <returns>True for ASCII CSS whitespace.</returns>
    internal static bool IsSpace(char value) => value is ' ' or '\t' or '\r' or '\n' or '\f';

    /// <summary>Advances across a CSS component and accounts for its nesting.</summary>
    /// <param name="source">The complete declaration or rule text.</param>
    /// <param name="next">The current character.</param>
    /// <param name="index">The next unread character.</param>
    /// <param name="nesting">The number of open components.</param>
    private static void ReadComponent(ReadOnlySpan<char> source, char next, ref int index, ref int nesting)
    {
        if (next is '(' or '[' or '{')
        {
            nesting++;
        }
        else if (next is ')' or ']' or '}' && nesting > 0)
        {
            nesting--;
        }

        SkipLiteral(source, next, ref index);
    }

    /// <summary>Advances across a character, escaped character or quoted CSS token.</summary>
    /// <param name="source">The complete CSS text.</param>
    /// <param name="next">The current character.</param>
    /// <param name="index">The beginning of the token.</param>
    private static void SkipLiteral(ReadOnlySpan<char> source, char next, ref int index)
    {
        index++;
        if (next == '\\' && index < source.Length)
        {
            index++;
        }

        if (next is not ('\'' or '"'))
        {
            return;
        }

        SkipString(source, next, ref index);
    }

    /// <summary>Advances through the rest of a quoted CSS token.</summary>
    /// <param name="source">The complete CSS text.</param>
    /// <param name="quote">The opening delimiter.</param>
    /// <param name="index">The cursor after the opening delimiter.</param>
    private static void SkipString(ReadOnlySpan<char> source, char quote, ref int index)
    {
        while (index < source.Length)
        {
            var current = source[index];
            index++;
            if (current == quote || current is '\r' or '\n' or '\f')
            {
                break;
            }

            if (current == '\\' && index < source.Length)
            {
                index++;
            }
        }
    }

    /// <summary>Consumes one CSS comment or leaves the cursor unchanged.</summary>
    /// <param name="source">The complete CSS text.</param>
    /// <param name="index">The next unread character.</param>
    /// <returns>Whether a comment was consumed.</returns>
    private static bool TrySkipComment(ReadOnlySpan<char> source, ref int index)
    {
        const string Start = "/*";
        const string End = "*/";
        if (source[index] != '/' || !source[index..].StartsWith(Start, StringComparison.Ordinal))
        {
            return false;
        }

        var content = index + Start.Length;
        var closing = source[content..].IndexOf(End, StringComparison.Ordinal);
        index = closing < 0 ? source.Length : content + closing + End.Length;
        return true;
    }
}
