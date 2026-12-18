// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Text;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Reads the printable ASCII card fields specified in FITS section 4.</summary>
internal static class FitsHeaderCards
{
    /// <summary>Advances to the next complete ASCII card.</summary>
    /// <param name="source">The complete file.</param>
    /// <param name="offset">The current offset to advance.</param>
    /// <param name="cancellationToken">Cancels header scanning.</param>
    /// <returns>The card just consumed.</returns>
    /// <exception cref="InvalidDataException">A card is truncated or contains non-ASCII characters.</exception>
    internal static ReadOnlySpan<byte> Read(ReadOnlySpan<byte> source, ref int offset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (offset > source.Length - FitsFraming.CardBytes)
        {
            throw new InvalidDataException("Truncated FITS header card.");
        }

        var card = source.Slice(offset, FitsFraming.CardBytes);
        if (card.IndexOfAnyExceptInRange(FitsFraming.Space, (byte)'~') >= 0)
        {
            throw new InvalidDataException("A FITS header card contains non-printable data.");
        }

        offset += FitsFraming.CardBytes;
        return card;
    }

    /// <summary>Gets the padded name of a header card.</summary>
    /// <param name="card">The complete card.</param>
    /// <returns>The keyword field.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<byte> Name(ReadOnlySpan<byte> card) => card[..FitsFraming.KeywordBytes];

    /// <summary>Reads an integer card from the required header sequence.</summary>
    /// <param name="source">The complete file.</param>
    /// <param name="offset">The current offset to advance.</param>
    /// <param name="keyword">The expected card name including its padding.</param>
    /// <param name="cancellationToken">Cancels header scanning.</param>
    /// <returns>The required integer.</returns>
    /// <exception cref="InvalidDataException">The expected integer card is missing or malformed.</exception>
    internal static long RequireInteger(ReadOnlySpan<byte> source, ref int offset, ReadOnlySpan<byte> keyword, CancellationToken cancellationToken)
    {
        var card = Read(source, ref offset, cancellationToken);
        if (!Name(card).SequenceEqual(keyword))
        {
            throw new InvalidDataException("Mandatory FITS cards are missing or out of order.");
        }

        return Integer(card);
    }

    /// <summary>Reads an integer from a FITS card.</summary>
    /// <param name="card">The complete card.</param>
    /// <returns>The signed integer.</returns>
    /// <exception cref="InvalidDataException">The card does not contain a signed integer.</exception>
    internal static long Integer(ReadOnlySpan<byte> card)
    {
        var token = Token(card);
        if (!Utf8Parser.TryParse(token, out long number, out var consumed) || consumed != token.Length)
        {
            throw new InvalidDataException("Invalid FITS integer.");
        }

        return number;
    }

    /// <summary>Reads a finite real, accepting the FITS D exponent.</summary>
    /// <param name="card">The complete card.</param>
    /// <returns>The parsed value.</returns>
    internal static double Real(ReadOnlySpan<byte> card)
    {
        var token = Token(card);
        var exponent = token.IndexOf((byte)'D');
        if (exponent < 0)
        {
            return FiniteReal(token);
        }

        Span<byte> normalized = stackalloc byte[FitsFraming.CardBytes];
        token.CopyTo(normalized);
        normalized[exponent] = (byte)'E';
        return FiniteReal(normalized[..token.Length]);
    }

    /// <summary>Reads a FITS logical marker.</summary>
    /// <param name="card">The complete card.</param>
    /// <returns>Whether the value is T.</returns>
    /// <exception cref="InvalidDataException">The card does not contain a FITS logical marker.</exception>
    internal static bool Logical(ReadOnlySpan<byte> card)
    {
        var token = Token(card);
        if (token.SequenceEqual("T"u8))
        {
            return true;
        }

        return token.SequenceEqual("F"u8) ? false : throw new InvalidDataException("Invalid FITS logical marker.");
    }

    /// <summary>Returns a quoted ASCII value with trailing FITS padding removed.</summary>
    /// <param name="card">The complete value card.</param>
    /// <returns>The text inside the quotes.</returns>
    /// <exception cref="InvalidDataException">The string is not a complete quoted FITS value.</exception>
    internal static ReadOnlySpan<byte> Quoted(ReadOnlySpan<byte> card)
    {
        var value = Value(card).TrimStart(FitsFraming.Space);
        if (value.IsEmpty || value[0] != (byte)'\'')
        {
            throw new InvalidDataException("Invalid FITS quoted string.");
        }

        var tail = value[1..];
        var end = tail.IndexOf((byte)'\'');
        if (end <= 0)
        {
            throw new InvalidDataException("Unterminated or empty FITS quoted string.");
        }

        return tail[..end].TrimEnd(FitsFraming.Space);
    }

    /// <summary>Reads the axis length associated with the expected NAXISn keyword.</summary>
    /// <param name="card">The complete card.</param>
    /// <param name="axis">The one-based axis number.</param>
    /// <returns>The nonnegative axis size.</returns>
    /// <exception cref="InvalidDataException">The axis card is malformed or out of order.</exception>
    internal static long AxisLength(ReadOnlySpan<byte> card, int axis)
    {
        const int PrefixBytes = 5;
        var keyword = Name(card);
        var index = keyword[PrefixBytes..].TrimEnd(FitsFraming.Space);
        if (!keyword[..PrefixBytes].SequenceEqual("NAXIS"u8)
            || index.IsEmpty
            || index[0] == (byte)'0'
            || index.IndexOfAnyExceptInRange((byte)'0', (byte)'9') >= 0
            || !Utf8Parser.TryParse(index, out int number, out var consumed)
            || number != axis
            || consumed != index.Length)
        {
            throw new InvalidDataException("FITS axis cards are missing or out of order.");
        }

        var length = Integer(card);
        return length >= 0 ? length : throw new InvalidDataException("A FITS axis has a negative length.");
    }

    /// <summary>Parses a complete finite ASCII real value.</summary>
    /// <param name="token">The number without spaces or comments.</param>
    /// <returns>The parsed number.</returns>
    /// <exception cref="InvalidDataException">The card does not contain a finite real number.</exception>
    private static double FiniteReal(ReadOnlySpan<byte> token)
    {
        if (!Utf8Parser.TryParse(token, out double number, out var consumed) || consumed != token.Length || !double.IsFinite(number))
        {
            throw new InvalidDataException("Invalid FITS real value.");
        }

        return number;
    }

    /// <summary>Strips comments and whitespace from a non-string FITS value.</summary>
    /// <param name="card">The complete card.</param>
    /// <returns>The unpadded value token.</returns>
    private static ReadOnlySpan<byte> Token(ReadOnlySpan<byte> card)
    {
        var value = Value(card);
        var comment = value.IndexOf((byte)'/');
        return (comment < 0 ? value : value[..comment]).Trim(FitsFraming.Space);
    }

    /// <summary>Gets the part of a card after the mandatory value indicator.</summary>
    /// <param name="card">The complete card.</param>
    /// <returns>The remaining field.</returns>
    /// <exception cref="InvalidDataException">The value indicator is missing.</exception>
    private static ReadOnlySpan<byte> Value(ReadOnlySpan<byte> card)
    {
        if (!card[FitsFraming.KeywordBytes..FitsFraming.ValueStart].SequenceEqual("= "u8))
        {
            throw new InvalidDataException("A FITS value card has no value indicator.");
        }

        return card[FitsFraming.ValueStart..];
    }
}
