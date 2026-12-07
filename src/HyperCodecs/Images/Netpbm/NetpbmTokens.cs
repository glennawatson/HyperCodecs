// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Netpbm;

/// <summary>Reads ASCII tokens without interpreting raw raster bytes as text.</summary>
internal static class NetpbmTokens
{
    /// <summary>The base of a decimal sample.</summary>
    private const int DecimalBase = 10;

    /// <summary>Gets the ASCII whitespace allowed in a Netpbm header.</summary>
    private static ReadOnlySpan<byte> Whitespace => " \t\r\n\v\f"u8;

    /// <summary>Checks whether a byte is ASCII whitespace.</summary>
    /// <param name="value">The byte to check.</param>
    /// <returns>Whether the byte is a separator.</returns>
    internal static bool IsWhitespace(byte value) => value is (byte)' ' or >= (byte)'\t' and <= (byte)'\r';

    /// <summary>Reads an unsigned decimal integer that fits the caller's limit.</summary>
    /// <param name="source">The remaining text.</param>
    /// <param name="maximum">The maximum permitted value.</param>
    /// <param name="cancellationToken">Cancels token scanning.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="InvalidDataException">The value is missing, malformed or above the permitted maximum.</exception>
    internal static int ReadNumber(ref ReadOnlySpan<byte> source, int maximum, CancellationToken cancellationToken)
    {
        SkipSeparators(ref source, cancellationToken);
        var end = source.IndexOfAnyExceptInRange((byte)'0', (byte)'9');
        var digits = end < 0 ? source : source[..end];
        if (digits.IsEmpty || (end >= 0 && !IsWhitespace(source[end]) && source[end] != (byte)'#'))
        {
            throw new InvalidDataException("Expected an unsigned decimal Netpbm sample or dimension.");
        }

        var value = ParseDigits(digits, maximum, cancellationToken);
        source = source[digits.Length..];
        return value;
    }

    /// <summary>Consumes spaces and comments without reading past the next token.</summary>
    /// <param name="source">The remaining header or plain raster.</param>
    /// <param name="cancellationToken">Cancels token scanning.</param>
    internal static void SkipSeparators(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            var next = source.IndexOfAnyExcept(Whitespace);
            source = next < 0 ? [] : source[next..];
            if (source.IsEmpty || source[0] != (byte)'#')
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            SkipComment(ref source);
        }
    }

    /// <summary>Consumes the single separator preceding a raw raster.</summary>
    /// <param name="source">The source following the last header token.</param>
    /// <exception cref="InvalidDataException">No whitespace separates the header and raster.</exception>
    internal static void SkipRasterSeparator(ref ReadOnlySpan<byte> source)
    {
        if (!source.IsEmpty && source[0] == (byte)'#')
        {
            SkipComment(ref source);
        }

        if (source.IsEmpty || !IsWhitespace(source[0]))
        {
            throw new InvalidDataException("The Netpbm header has no raster separator.");
        }

        // Whitespace and '#' are valid raw samples after this byte.
        source = source[1..];
    }

    /// <summary>Removes ASCII whitespace from both ends of a header line.</summary>
    /// <param name="line">The line without its terminating LF.</param>
    /// <returns>The trimmed line.</returns>
    internal static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> line)
    {
        var first = line.IndexOfAnyExcept(Whitespace);
        return first < 0 ? [] : line[first..(line.LastIndexOfAnyExcept(Whitespace) + 1)];
    }

    /// <summary>Accumulates digits without integer overflow.</summary>
    /// <param name="digits">The nonempty ASCII digits.</param>
    /// <param name="maximum">The maximum permitted value.</param>
    /// <param name="cancellationToken">Cancels token scanning.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="InvalidDataException">The value exceeds the maximum.</exception>
    private static int ParseDigits(ReadOnlySpan<byte> digits, int maximum, CancellationToken cancellationToken)
    {
        // Leading zeroes do not count towards the significant digit limit.
        var first = digits.IndexOfAnyExcept((byte)'0');
        cancellationToken.ThrowIfCancellationRequested();
        if (first < 0)
        {
            return 0;
        }

        var value = 0;
        foreach (var digit in digits[first..])
        {
            var next = ((long)value * DecimalBase) + digit - (byte)'0';
            if (next > maximum)
            {
                throw new InvalidDataException("A Netpbm sample or dimension exceeds its limit.");
            }

            value = (int)next;
        }

        return value;
    }

    /// <summary>Skips a comment but preserves its terminating newline.</summary>
    /// <param name="source">The source starting with a comment marker.</param>
    private static void SkipComment(ref ReadOnlySpan<byte> source)
    {
        var end = source.IndexOfAny((byte)'\r', (byte)'\n');
        source = end < 0 ? [] : source[end..];
    }
}
