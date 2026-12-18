// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Xbm;

/// <summary>Reads ASCII tokens from the limited XBM declaration grammar.</summary>
internal ref struct XbmReader
{
    /// <summary>The characters allowed in literals and identifier bodies.</summary>
    private static readonly SearchValues<byte> WordCharacters =
        SearchValues.Create("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz"u8);

    /// <summary>The ASCII whitespace allowed between tokens.</summary>
    private static readonly SearchValues<byte> Whitespace = SearchValues.Create(" \t\r\n\f\v"u8);

    /// <summary>Checks for cancellation during token scans.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The unread input.</summary>
    private ReadOnlySpan<byte> _source;

    /// <summary>Initializes a new instance of the <see cref="XbmReader"/> struct.</summary>
    /// <param name="source">The encoded XBM file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    internal XbmReader(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var utf8ByteOrderMark = "\uFEFF"u8;
        _source = source.StartsWith(utf8ByteOrderMark) ? source[utf8ByteOrderMark.Length..] : source;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Reads the next identifier or the digits of an integer, without any surrounding trivia.</summary>
    /// <returns>The token, or an empty span at punctuation or end of input.</returns>
    internal ReadOnlySpan<byte> ReadWord()
    {
        SkipTrivia();
        var end = _source.IndexOfAnyExcept(WordCharacters);
        return Take(end < 0 ? _source.Length : end);
    }

    /// <summary>Reads a signed C integer literal without evaluating expressions.</summary>
    /// <returns>The parsed integer.</returns>
    internal int ReadInteger()
    {
        var negative = TryConsume((byte)'-');
        if (!negative)
        {
            _ = TryConsume((byte)'+');
        }

        return XbmInteger.Parse(ReadWord(), negative);
    }

    /// <summary>Consumes punctuation when it matches the next non-trivia byte.</summary>
    /// <param name="value">The required byte.</param>
    /// <returns>Whether the byte matched.</returns>
    internal bool TryConsume(byte value)
    {
        if (!Peek(value))
        {
            return false;
        }

        _source = _source[1..];
        return true;
    }

    /// <summary>Checks the next non-trivia byte without consuming it.</summary>
    /// <param name="value">The candidate byte.</param>
    /// <returns>Whether the byte matches.</returns>
    internal bool Peek(byte value)
    {
        SkipTrivia();
        return !_source.IsEmpty && _source[0] == value;
    }

    /// <summary>Consumes required punctuation.</summary>
    /// <param name="value">The required byte.</param>
    /// <exception cref="InvalidDataException">The next token is not the required punctuation.</exception>
    internal void Require(byte value)
    {
        if (!TryConsume(value))
        {
            throw new InvalidDataException("Unexpected punctuation in the XBM file.");
        }
    }

    /// <summary>Rejects unexpected content after the bitmap.</summary>
    /// <exception cref="InvalidDataException">The bitmap is followed by non-trivia content.</exception>
    internal void RequireEnd()
    {
        SkipTrivia();
        if (!_source.IsEmpty)
        {
            throw new InvalidDataException("Unexpected content after the XBM initializer.");
        }
    }

    /// <summary>Advances past a prefix of the unread source.</summary>
    /// <param name="length">The number of bytes to consume.</param>
    /// <returns>The consumed bytes.</returns>
    private ReadOnlySpan<byte> Take(int length)
    {
        var value = _source[..length];
        _source = _source[length..];
        return value;
    }

    /// <summary>Advances past whitespace and C comments.</summary>
    private void SkipTrivia()
    {
        do
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var next = _source.IndexOfAnyExcept(Whitespace);
            _source = next < 0 ? [] : _source[next..];
        }
        while (SkipComment());
    }

    /// <summary>Consumes one comment when present.</summary>
    /// <returns>Whether a comment was consumed.</returns>
    /// <exception cref="InvalidDataException">A block comment has no closing delimiter.</exception>
    private bool SkipComment()
    {
        if (_source.StartsWith("//"u8))
        {
            var end = _source.IndexOfAny((byte)'\r', (byte)'\n');
            _source = end < 0 ? [] : _source[end..];
            return true;
        }

        var opener = "/*"u8;
        if (!_source.StartsWith(opener))
        {
            return false;
        }

        var closer = "*/"u8;
        var body = _source[opener.Length..];
        var close = body.IndexOf(closer);
        if (close < 0)
        {
            throw new InvalidDataException("Unterminated XBM block comment.");
        }

        _source = body[(close + closer.Length)..];
        return true;
    }
}
