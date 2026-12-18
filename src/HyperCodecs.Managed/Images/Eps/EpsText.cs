// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Text;

namespace HyperCodecs.Images.Eps;

/// <summary>Scans the ASCII syntax shared by document structuring conventions and PostScript.</summary>
internal static class EpsText
{
    /// <summary>Whitespace bytes recognized by the PostScript scanner.</summary>
    private static readonly SearchValues<byte> Whitespace = SearchValues.Create(" \t\r\n\f\0"u8);

    /// <summary>Separators and delimiters that end an executable token.</summary>
    private static readonly SearchValues<byte> CommandSeparators = SearchValues.Create(" \t\r\n\f\0%()<>[]{}/"u8);

    /// <summary>Checks the document signature line.</summary>
    /// <param name="line">The first line of the PostScript section.</param>
    /// <returns>Whether the line names the Adobe EPS format.</returns>
    internal static bool HasHeader(ReadOnlySpan<byte> line)
    {
        var adobe = "%!PS-Adobe-"u8;
        var encapsulatedPostScript = "EPSF-"u8;
        var version = ReadWord(ref line);
        var format = ReadWord(ref line);
        return version.StartsWith(adobe) && IsVersion(version[adobe.Length..])
            && format.StartsWith(encapsulatedPostScript) && IsVersion(format[encapsulatedPostScript.Length..]);
    }

    /// <summary>Consumes a line terminated by CR, LF or both.</summary>
    /// <param name="source">The unconsumed text.</param>
    /// <returns>The line without its terminator.</returns>
    internal static ReadOnlySpan<byte> ReadLine(ref ReadOnlySpan<byte> source)
    {
        var end = source.IndexOfAny((byte)'\r', (byte)'\n');
        if (end < 0)
        {
            var lastLine = source;
            source = [];
            return lastLine;
        }

        var line = source[..end];
        var hasCarriageReturn = source[end] == '\r';
        source = source[(end + 1)..];
        if (hasCarriageReturn && !source.IsEmpty && source[0] == '\n')
        {
            source = source[1..];
        }

        return line;
    }

    /// <summary>Consumes a whitespace-delimited word in a document structuring conventions comment.</summary>
    /// <param name="source">The unconsumed text.</param>
    /// <returns>The next word or an empty span.</returns>
    internal static ReadOnlySpan<byte> ReadWord(ref ReadOnlySpan<byte> source)
    {
        source = TrimStart(source);
        var end = source.IndexOfAny(Whitespace);
        if (end < 0)
        {
            var lastWord = source;
            source = [];
            return lastWord;
        }

        var word = source[..end];
        source = source[end..];
        return word;
    }

    /// <summary>Reads a drawing token without consuming adjacent PostScript delimiters.</summary>
    /// <param name="source">The unconsumed text starting at a non-whitespace byte.</param>
    /// <returns>The next token or one unsupported delimiter.</returns>
    internal static ReadOnlySpan<byte> ReadCommand(ref ReadOnlySpan<byte> source)
    {
        var delimiter = source.IndexOfAny(CommandSeparators);
        var length = delimiter < 0 ? source.Length : Math.Max(1, delimiter);
        var token = source[..length];
        source = source[length..];
        return token;
    }

    /// <summary>Consumes a signed integer field in a document structuring conventions comment.</summary>
    /// <param name="source">The unconsumed comment.</param>
    /// <returns>The complete integer field.</returns>
    /// <exception cref="InvalidDataException">The comment field is not a valid signed integer.</exception>
    internal static int ReadInteger(ref ReadOnlySpan<byte> source)
    {
        var word = ReadWord(ref source);
        return Utf8Parser.TryParse(word, out int value, out var used) && used == word.Length
            ? value
            : throw new InvalidDataException("Invalid DSC integer.");
    }

    /// <summary>Skips all leading PostScript whitespace.</summary>
    /// <param name="source">The unconsumed text.</param>
    /// <returns>The text without leading whitespace.</returns>
    internal static ReadOnlySpan<byte> TrimStart(ReadOnlySpan<byte> source)
    {
        var start = source.IndexOfAnyExcept(Whitespace);
        return start < 0 ? [] : source[start..];
    }

    /// <summary>Checks an Adobe version number without converting it.</summary>
    /// <param name="source">The suffix containing the version.</param>
    /// <returns>Whether the suffix contains a major and minor version.</returns>
    private static bool IsVersion(ReadOnlySpan<byte> source)
    {
        var dot = source.IndexOf((byte)'.');
        return dot > 0 && dot < source.Length - 1
            && source[..dot].IndexOfAnyExceptInRange((byte)'0', (byte)'9') < 0
            && source[(dot + 1)..].IndexOfAnyExceptInRange((byte)'0', (byte)'9') < 0;
    }
}
