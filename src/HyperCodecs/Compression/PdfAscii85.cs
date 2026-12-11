// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Compression;

/// <summary>Encodes and decodes the PDF and PostScript ASCII85 filter (ISO 32000-2, 7.4.3).</summary>
public static class PdfAscii85
{
    /// <summary>The characters in a group.</summary>
    private const int GroupLength = 5;

    /// <summary>The bytes a group holds.</summary>
    private const int GroupBytes = 4;

    /// <summary>The base of the encoding.</summary>
    private const uint Base = 85;

    /// <summary>The first digit character.</summary>
    private const byte FirstDigit = (byte)'!';

    /// <summary>The last digit character.</summary>
    private const byte LastDigit = (byte)'u';

    /// <summary>The character that stands for four zero bytes.</summary>
    private const byte ZeroGroup = (byte)'z';

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The fewest characters in a final partial group that give a byte.</summary>
    private const int MinimumPartialLength = 2;

    /// <summary>The characters written on a line before a line feed.</summary>
    private const int LineLength = 75;

    /// <summary>The encoded bytes between cancellation checks.</summary>
    private const int CancellationMask = 4095;

    /// <summary>Gets an output capacity for <see cref="Encode"/>.</summary>
    /// <param name="sourceLength">The bytes to encode.</param>
    /// <returns>A capacity that fits the encoded text, line feeds and end marker.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative or the text would not fit in an array.</exception>
    public static int GetMaximumEncodedLength(int sourceLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceLength);
        var characters = ((sourceLength + GroupBytes - 1L) / GroupBytes) * GroupLength;
        var length = characters + (characters / LineLength) + 1 + "~>"u8.Length;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, (long)Array.MaxLength, nameof(sourceLength));
        return (int)length;
    }

    /// <summary>
    /// Encodes bytes as base-85: five characters for four bytes, 'z' for four zero bytes, and n + 1 characters for a final
    /// group of n bytes. A line feed follows each line of at least 75 characters, and the text ends with '~&gt;'.
    /// </summary>
    /// <param name="source">The bytes.</param>
    /// <param name="destination">The text, at least <see cref="GetMaximumEncodedLength"/> bytes. It must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels between groups.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the source.</exception>
    public static int Encode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        PdfFilterChecks.CheckDestination(source, destination, GetMaximumEncodedLength(source.Length));
        var written = 0;
        var column = 0;
        var index = 0;
        for (; index + GroupBytes <= source.Length; index += GroupBytes)
        {
            PdfFilterChecks.CheckCancellation(index, CancellationMask, cancellationToken);
            var value = BinaryPrimitives.ReadUInt32BigEndian(source[index..]);
            var characters = value == 0 ? WriteZeroGroup(destination[written..]) : WriteDigits(value, GroupLength, destination[written..]);
            written += characters;
            column += characters;
            if (column < LineLength)
            {
                continue;
            }

            destination[written] = (byte)'\n';
            written++;
            column = 0;
        }

        written += WritePartialGroup(source[index..], destination[written..]);
        "~>"u8.CopyTo(destination[written..]);
        return written + "~>"u8.Length;
    }

    /// <summary>Gets an output capacity for <see cref="Decode"/>, counting the 'z' groups that expand.</summary>
    /// <param name="source">The encoded text.</param>
    /// <returns>A capacity that fits the decoded bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The decoded bytes would not fit in an array.</exception>
    public static int GetMaximumDecodedLength(ReadOnlySpan<byte> source)
    {
        long zeros = source.Count(ZeroGroup);
        var length = (zeros * GroupBytes) + ((source.Length - zeros) * GroupBytes / GroupLength) + GroupBytes;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, (long)Array.MaxLength, nameof(source));
        return (int)length;
    }

    /// <summary>
    /// Decodes base-85 text up to the first character that is not a digit, 'z' or PDF white space, normally the '~&gt;' end
    /// marker. A leading '&lt;~' is skipped.
    /// </summary>
    /// <param name="source">The encoded text.</param>
    /// <param name="destination">The bytes, at least <see cref="GetMaximumDecodedLength"/>. It must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels between groups.</param>
    /// <returns>
    /// The bytes written, and whether the text held only digits, 'z' and white space before its end marker, no 'z' inside a
    /// group, no group above 2^32 - 1 and no final group of one character.
    /// </returns>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the source.</exception>
    public static PdfTextDecodeResult Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        PdfFilterChecks.CheckDestination(source, destination, GetMaximumDecodedLength(source));
        return DecodeText(source, destination, out _, cancellationToken);
    }

    /// <summary>Decodes the available ASCII85 bytes up to the destination limit.</summary>
    /// <param name="source">The encoded text.</param>
    /// <param name="destination">The output limit. It must not overlap the source.</param>
    /// <param name="truncated">Whether another decoded byte would exceed the output limit.</param>
    /// <param name="cancellationToken">Cancels between groups.</param>
    /// <returns>The bytes written and whether the inspected text conformed to the filter.</returns>
    /// <exception cref="ArgumentException">The source overlaps the destination.</exception>
    public static PdfTextDecodeResult DecodePrefix(ReadOnlySpan<byte> source, Span<byte> destination, out bool truncated, CancellationToken cancellationToken)
    {
        PdfFilterChecks.CheckDestination(source, destination, 0);
        cancellationToken.ThrowIfCancellationRequested();
        return DecodeText(source, destination, out truncated, cancellationToken);
    }

    /// <summary>Reads groups until the data ends or another decoded byte exceeds the limit.</summary>
    /// <param name="source">The encoded text.</param>
    /// <param name="destination">The decoded bytes.</param>
    /// <param name="truncated">Whether the output limit was exceeded.</param>
    /// <param name="cancellationToken">Cancels between groups.</param>
    /// <returns>The bytes written and conformance of the inspected text.</returns>
    private static PdfTextDecodeResult DecodeText(ReadOnlySpan<byte> source, Span<byte> destination, out bool truncated, CancellationToken cancellationToken)
    {
        source = SkipPrefix(source);
        var state = new Ascii85State(0, 0, 0, true, false);
        var index = 0;
        for (; index < source.Length && !state.Truncated; index++)
        {
            PdfFilterChecks.CheckCancellation(index, CancellationMask, cancellationToken);
            if (TryRead(source[index], ref state, destination))
            {
                continue;
            }

            state = state with { Conforming = state.Conforming && IsEndMarker(source, index) };
            break;
        }

        var room = destination[state.Written..];
        truncated = state.Truncated || state.Count - 1 > room.Length;
        var written = state.Written + WritePartial(unchecked((uint)state.Value), state.Count, room);
        return new(written, state.Conforming && state.Count != 1);
    }

    /// <summary>Applies one character to the group being read.</summary>
    /// <param name="character">The character.</param>
    /// <param name="state">The group so far.</param>
    /// <param name="destination">The decoded bytes.</param>
    /// <returns>False at a character that ends the data.</returns>
    private static bool TryRead(byte character, ref Ascii85State state, Span<byte> destination)
    {
        if (character is >= FirstDigit and <= LastDigit)
        {
            var value = (state.Value * Base) + (uint)(character - FirstDigit);
            var count = state.Count + 1;
            if (count < GroupLength)
            {
                state = state with { Value = value, Count = count };
                return true;
            }

            state = FinishGroup(destination, state, unchecked((uint)value), value <= uint.MaxValue);
            return true;
        }

        if (character == ZeroGroup)
        {
            // A 'z' is a whole group, so it drops any partial group before it.
            state = FinishGroup(destination, state, 0, state.Count == 0);
            return true;
        }

        return PdfWhitespace.Contains(character);
    }

    /// <summary>Writes the most significant bytes of one group, up to the available output.</summary>
    /// <param name="destination">The decoded bytes.</param>
    /// <param name="state">The current group and output position.</param>
    /// <param name="value">The group value.</param>
    /// <param name="conforming">Whether the group is valid.</param>
    /// <returns>The state after writing the group.</returns>
    private static Ascii85State FinishGroup(Span<byte> destination, Ascii85State state, uint value, bool conforming)
    {
        var target = destination[state.Written..];
        if (target.Length >= GroupBytes)
        {
            BinaryPrimitives.WriteUInt32BigEndian(target, value);
            return new(0, 0, state.Written + GroupBytes, state.Conforming && conforming, false);
        }

        WriteLeadingBytes(value, target);
        return new(0, 0, destination.Length, state.Conforming && conforming, true);
    }

    /// <summary>Determines whether a character starts the '~&gt;' end marker; a '~' that ends the text counts.</summary>
    /// <param name="source">The encoded text.</param>
    /// <param name="index">The character's position.</param>
    /// <returns>Whether the text ended properly.</returns>
    private static bool IsEndMarker(ReadOnlySpan<byte> source, int index) =>
        source[index] == (byte)'~' && (index + 1 >= source.Length || source[index + 1] == (byte)'>');

    /// <summary>Skips leading white space and an optional '&lt;~'.</summary>
    /// <param name="source">The encoded text.</param>
    /// <returns>The text after the prefix.</returns>
    private static ReadOnlySpan<byte> SkipPrefix(ReadOnlySpan<byte> source)
    {
        var start = source.IndexOfAnyExcept(PdfWhitespace.Characters);
        var rest = start < 0 ? [] : source[start..];
        return rest.StartsWith("<~"u8) ? rest["<~"u8.Length..] : rest;
    }

    /// <summary>Writes a final group of two to five characters, padded with the highest digit; it gives one byte fewer than its characters.</summary>
    /// <param name="value">The value so far.</param>
    /// <param name="count">The characters in the group.</param>
    /// <param name="destination">The space after the decoded bytes.</param>
    /// <returns>The bytes written.</returns>
    private static int WritePartial(uint value, int count, Span<byte> destination)
    {
        if (count < MinimumPartialLength)
        {
            return 0;
        }

        for (var digit = count; digit < GroupLength; digit++)
        {
            value = unchecked((value * Base) + (LastDigit - FirstDigit));
        }

        var written = Math.Min(count - 1, destination.Length);
        WriteLeadingBytes(value, destination[..written]);
        return written;
    }

    /// <summary>Writes the leading bytes of a big-endian group.</summary>
    /// <param name="value">The group value.</param>
    /// <param name="destination">The bytes that fit.</param>
    private static void WriteLeadingBytes(uint value, Span<byte> destination)
    {
        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = (byte)(value >> ((GroupBytes - 1 - index) * ByteBits));
        }
    }

    /// <summary>Writes the 'z' that stands for four zero bytes.</summary>
    /// <param name="destination">The space to write to.</param>
    /// <returns>The characters written.</returns>
    private static int WriteZeroGroup(Span<byte> destination)
    {
        destination[0] = ZeroGroup;
        return 1;
    }

    /// <summary>Writes the leading base-85 digits of a group, most significant first.</summary>
    /// <param name="value">The group value.</param>
    /// <param name="count">The digits to write, from two to five.</param>
    /// <param name="destination">The space to write to.</param>
    /// <returns>The characters written.</returns>
    private static int WriteDigits(uint value, int count, Span<byte> destination)
    {
        if (count == GroupLength)
        {
            // A whole group's digits go straight into place, least significant last.
            var group = destination[..GroupLength];
            for (var index = GroupLength - 1; index >= 0; index--)
            {
                group[index] = (byte)((value % Base) + FirstDigit);
                value /= Base;
            }

            return GroupLength;
        }

        Span<byte> digits = stackalloc byte[GroupLength];
        for (var index = GroupLength - 1; index >= 0; index--)
        {
            digits[index] = (byte)((value % Base) + FirstDigit);
            value /= Base;
        }

        digits[..count].CopyTo(destination);
        return count;
    }

    /// <summary>Writes a final group of one to three bytes: zero padded, never a 'z', and cut to n + 1 characters.</summary>
    /// <param name="tail">The remaining bytes.</param>
    /// <param name="destination">The space to write to.</param>
    /// <returns>The characters written.</returns>
    private static int WritePartialGroup(ReadOnlySpan<byte> tail, Span<byte> destination)
    {
        if (tail.IsEmpty)
        {
            return 0;
        }

        Span<byte> padded = stackalloc byte[GroupBytes];
        padded.Clear();
        tail.CopyTo(padded);
        return WriteDigits(BinaryPrimitives.ReadUInt32BigEndian(padded), tail.Length + 1, destination);
    }

    /// <summary>The group being read.</summary>
    /// <param name="Value">The group's value so far, which can pass 2^32 - 1 in damaged text.</param>
    /// <param name="Count">The digits read in the group.</param>
    /// <param name="Written">The bytes decoded before the group.</param>
    /// <param name="Conforming">Whether the text has followed the filter's rules so far.</param>
    /// <param name="Truncated">Whether a complete group did not fit.</param>
    private readonly record struct Ascii85State(ulong Value, int Count, int Written, bool Conforming, bool Truncated);
}
