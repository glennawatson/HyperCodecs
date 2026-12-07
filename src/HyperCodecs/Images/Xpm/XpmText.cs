// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Xpm;

/// <summary>Reads XPM records from plain lines or a C string array.</summary>
internal ref struct XpmText
{
    /// <summary>Whether the records are C literals.</summary>
    private readonly bool _quoted;

    /// <summary>Cancels record scanning.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The data remaining after the current record.</summary>
    private ReadOnlySpan<byte> _remaining;

    /// <summary>The reusable buffer for escaped C literals.</summary>
    private byte[]? _unescaped;

    /// <summary>Initializes a new instance of the <see cref="XpmText"/> struct.</summary>
    /// <param name="source">The terminated or unterminated text document.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <exception cref="InvalidDataException">The XPM signature is missing.</exception>
    internal XpmText(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        _remaining = Start(source);
        _quoted = _remaining.StartsWith("/*"u8);
        if (!Matches(_remaining))
        {
            throw new InvalidDataException("The XPM signature is missing.");
        }

        if (_quoted)
        {
            OpenArray();
        }
        else
        {
            _ = ReadLine();
        }
    }

    /// <summary>Recognizes plain XPM2 and C-array XPM signatures.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the input starts with an XPM signature.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source)
    {
        source = Start(source);
        return source.StartsWith("/* XPM */"u8)
            || source.StartsWith("/* XPM2 C */"u8)
            || (source.StartsWith("!"u8) && IsPlainSignature(source));
    }

    /// <summary>Reads one image record, preserving leading and trailing spaces.</summary>
    /// <returns>The record until the next read.</returns>
    internal ReadOnlySpan<byte> Read()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (_quoted)
        {
            return ReadLiteral();
        }

        ReadOnlySpan<byte> line;
        do
        {
            line = ReadLine();
            _cancellationToken.ThrowIfCancellationRequested();
        }
        while (line.StartsWith("!"u8));

        return line;
    }

    /// <summary>Validates the end of the C array if present.</summary>
    internal void Finish()
    {
        if (!_quoted)
        {
            return;
        }

        SkipCTrivia();
        Consume((byte)'}');
        SkipCTrivia();
        Consume((byte)';');
    }

    /// <summary>Returns a borrowed buffer if escaped records needed one.</summary>
    internal void Dispose()
    {
        if (_unescaped is null)
        {
            return;
        }

        ArrayPool<byte>.Shared.Return(_unescaped);
        _unescaped = null;
    }

    /// <summary>Checks the complete plain-text signature line.</summary>
    /// <param name="source">The text starting at its first nonblank byte.</param>
    /// <returns>Whether the line describes a natural XPM2 image.</returns>
    private static bool IsPlainSignature(ReadOnlySpan<byte> source)
    {
        var end = source.IndexOfAny((byte)'\r', (byte)'\n');
        var line = end >= 0 ? source[..end] : source;
        if (!XpmWords.Take(ref line).SequenceEqual("!"u8) || !XpmWords.Take(ref line).SequenceEqual("XPM2"u8))
        {
            return false;
        }

        var syntax = XpmWords.Take(ref line);
        return (syntax.IsEmpty || syntax.SequenceEqual("natural"u8)) && XpmWords.Take(ref line).IsEmpty;
    }

    /// <summary>Moves past an optional UTF-8 marker and leading whitespace.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>The span beginning at the signature.</returns>
    private static ReadOnlySpan<byte> Start(ReadOnlySpan<byte> source)
    {
        ReadOnlySpan<byte> utf8Marker = [0xEF, 0xBB, 0xBF];
        if (source.StartsWith(utf8Marker))
        {
            source = source[utf8Marker.Length..];
        }

        return source.TrimStart(" \t\r\n"u8);
    }

    /// <summary>Moves to the array initializer without interpreting C expressions.</summary>
    /// <exception cref="InvalidDataException">The initializer is missing or malformed.</exception>
    private void OpenArray()
    {
        while (true)
        {
            SkipCTrivia();
            if (_remaining.IsEmpty)
            {
                throw new InvalidDataException("The XPM array initializer is missing.");
            }

            var current = _remaining[0];
            _remaining = _remaining[1..];
            if (current is (byte)'{')
            {
                return;
            }

            if (!char.IsAsciiLetterOrDigit((char)current) && current is not ((byte)'*' or (byte)'[' or (byte)']' or (byte)'=' or (byte)'_'))
            {
                throw new InvalidDataException("Invalid XPM array declaration.");
            }
        }
    }

    /// <summary>Moves past whitespace and comments outside quoted records.</summary>
    /// <exception cref="InvalidDataException">The comment ends without a closing marker.</exception>
    private void SkipCTrivia()
    {
        while (true)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            _remaining = _remaining.TrimStart(" \t\r\n"u8);
            if (_remaining.StartsWith("//"u8))
            {
                _ = ReadLine();
            }
            else if (_remaining.StartsWith("/*"u8))
            {
                var afterOpen = _remaining["/*"u8.Length..];
                var end = afterOpen.IndexOf("*/"u8);
                if (end < 0)
                {
                    throw new InvalidDataException("An XPM comment is not closed.");
                }

                _remaining = afterOpen[(end + "*/"u8.Length)..];
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>Reads the next quoted record and its array delimiter.</summary>
    /// <returns>The literal bytes.</returns>
    private ReadOnlySpan<byte> ReadLiteral()
    {
        SkipCTrivia();
        Consume((byte)'"');
        var literal = FindLiteral();
        SkipCTrivia();
        if (!_remaining.StartsWith("}"u8))
        {
            Consume((byte)',');
        }

        return literal.Contains((byte)'\\') ? Unescape(literal) : literal;
    }

    /// <summary>Finds the closing quote, ignoring escaped quotes.</summary>
    /// <returns>The bytes between the literal delimiters.</returns>
    /// <exception cref="InvalidDataException">The string is not closed on its line.</exception>
    private ReadOnlySpan<byte> FindLiteral()
    {
        var tail = _remaining;
        while (true)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var marker = tail.IndexOfAny("\"\\\r\n"u8);
            if (marker < 0)
            {
                throw new InvalidDataException("An XPM string is not closed.");
            }

            if (tail[marker] == (byte)'"')
            {
                var result = _remaining[..(_remaining.Length - tail.Length + marker)];
                _remaining = tail[(marker + 1)..];
                return result;
            }

            if (tail[marker] != (byte)'\\' || marker == tail.Length - 1)
            {
                throw new InvalidDataException("Invalid line ending in an XPM string.");
            }

            tail = tail[(marker + "\\a"u8.Length)..];
        }
    }

    /// <summary>Decodes the escapes used for literal ASCII pixmap data.</summary>
    /// <param name="literal">The input between quotes.</param>
    /// <returns>The decoded literal, in the reader's reusable buffer.</returns>
    /// <exception cref="InvalidDataException">The literal contains an unsupported escape.</exception>
    private ReadOnlySpan<byte> Unescape(ReadOnlySpan<byte> literal)
    {
        if (_unescaped is null || _unescaped.Length < literal.Length)
        {
            Dispose();
            _unescaped = ArrayPool<byte>.Shared.Rent(literal.Length);
        }

        var length = 0;
        while (!literal.IsEmpty)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var escape = literal.IndexOf((byte)'\\');
            if (escape < 0)
            {
                literal.CopyTo(_unescaped.AsSpan(length));
                return _unescaped.AsSpan(0, length + literal.Length);
            }

            literal[..escape].CopyTo(_unescaped.AsSpan(length));
            length += escape;
            _unescaped[length] = literal[escape + 1] switch
            {
                (byte)'\\' => (byte)'\\',
                (byte)'"' => (byte)'"',
                (byte)'t' => (byte)'\t',
                (byte)'?' => (byte)'?',
                _ => throw new InvalidDataException("Unsupported escape in an XPM string."),
            };
            length++;
            literal = literal[(escape + "\\a"u8.Length)..];
        }

        return _unescaped.AsSpan(0, length);
    }

    /// <summary>Reads a plain line and strips only its line terminator.</summary>
    /// <returns>The line, including any pixel spaces.</returns>
    /// <exception cref="InvalidDataException">No input remains.</exception>
    private ReadOnlySpan<byte> ReadLine()
    {
        if (_remaining.IsEmpty)
        {
            throw new InvalidDataException("Unexpected end of XPM data.");
        }

        var end = _remaining.IndexOfAny((byte)'\r', (byte)'\n');
        if (end < 0)
        {
            var last = _remaining;
            _remaining = [];
            return last;
        }

        var line = _remaining[..end];
        var carriageReturn = _remaining[end] == (byte)'\r';
        _remaining = _remaining[(end + 1)..];
        if (carriageReturn && _remaining.StartsWith("\n"u8))
        {
            _remaining = _remaining[1..];
        }

        return line;
    }

    /// <summary>Consumes required C punctuation.</summary>
    /// <param name="expected">The expected punctuation byte.</param>
    /// <exception cref="InvalidDataException">The punctuation is not present.</exception>
    private void Consume(byte expected)
    {
        if (_remaining.IsEmpty || _remaining[0] != expected)
        {
            throw new InvalidDataException("Invalid punctuation in the XPM array.");
        }

        _remaining = _remaining[1..];
    }
}
