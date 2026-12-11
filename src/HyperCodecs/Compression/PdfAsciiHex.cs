// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Compression;

/// <summary>Encodes and decodes the PDF and PostScript ASCIIHex filter (ISO 32000-2, 7.4.2).</summary>
public static class PdfAsciiHex
{
    /// <summary>The hexadecimal digits that make one byte.</summary>
    private const int DigitsPerByte = 2;

    /// <summary>The bytes written on each line, which keeps lines under 80 characters.</summary>
    private const int BytesPerLine = 36;

    /// <summary>The encoded bytes decoded between cancellation checks.</summary>
    private const int ChunkLength = 4096;

    /// <summary>The bits in one hexadecimal digit.</summary>
    private const int DigitBits = 4;

    /// <summary>Marks that no high digit is waiting for its pair.</summary>
    private const int NoDigit = -1;

    /// <summary>The value of the letter after nine, upper or lower case.</summary>
    private const int TenDigit = 10;

    /// <summary>The end-of-data marker.</summary>
    private const byte EndMarker = (byte)'>';

    /// <summary>The hexadecimal digits in either case.</summary>
    private static readonly SearchValues<byte> HexDigits = SearchValues.Create("0123456789ABCDEFabcdef"u8);

    /// <summary>Gets an output capacity for <see cref="Encode"/>.</summary>
    /// <param name="sourceLength">The bytes to encode.</param>
    /// <returns>A capacity that fits the digits, line feeds and end marker.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative or the text would not fit in an array.</exception>
    public static int GetMaximumEncodedLength(int sourceLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceLength);
        var length = ((long)sourceLength * DigitsPerByte) + (sourceLength / BytesPerLine) + 1;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, (long)Array.MaxLength, nameof(sourceLength));
        return (int)length;
    }

    /// <summary>Encodes bytes as upper-case hexadecimal digits in lines of 72 digits, ending with the '&gt;' marker.</summary>
    /// <param name="source">The bytes.</param>
    /// <param name="destination">The text, at least <see cref="GetMaximumEncodedLength"/> bytes. It must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels between lines.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the source.</exception>
    public static int Encode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        PdfFilterChecks.CheckDestination(source, destination, GetMaximumEncodedLength(source.Length));
        var written = 0;
        for (var offset = 0; offset < source.Length; offset += BytesPerLine)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = source.Slice(offset, Math.Min(BytesPerLine, source.Length - offset));
            _ = Convert.TryToHexString(line, destination[written..], out var digits);
            written += digits;
            if (offset + line.Length >= source.Length)
            {
                continue;
            }

            destination[written] = (byte)'\n';
            written++;
        }

        destination[written] = EndMarker;
        return written + 1;
    }

    /// <summary>Gets an output capacity for <see cref="Decode"/>.</summary>
    /// <param name="sourceLength">The encoded text's length.</param>
    /// <returns>A capacity that fits the decoded bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative.</exception>
    public static int GetMaximumDecodedLength(int sourceLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceLength);
        return (sourceLength / DigitsPerByte) + 1;
    }

    /// <summary>
    /// Decodes hexadecimal digits up to the '&gt;' marker, skipping white space. A final odd digit is completed with zero.
    /// Other characters are skipped too, so a reader still shows the rest.
    /// </summary>
    /// <param name="source">The encoded text.</param>
    /// <param name="destination">The bytes, at least <see cref="GetMaximumDecodedLength"/>. It must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels between chunks of text.</param>
    /// <returns>The bytes written, and whether the text held only hexadecimal digits and PDF white space.</returns>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the source.</exception>
    public static PdfTextDecodeResult Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        PdfFilterChecks.CheckDestination(source, destination, GetMaximumDecodedLength(source.Length));
        return DecodeText(source, destination, out _, cancellationToken);
    }

    /// <summary>Decodes the available hexadecimal bytes up to the destination limit.</summary>
    /// <param name="source">The encoded text.</param>
    /// <param name="destination">The output limit. It must not overlap the source.</param>
    /// <param name="truncated">Whether another decoded byte would exceed the output limit.</param>
    /// <param name="cancellationToken">Cancels between chunks of text.</param>
    /// <returns>The bytes written and whether the inspected text conformed to the filter.</returns>
    /// <exception cref="ArgumentException">The source overlaps the destination.</exception>
    public static PdfTextDecodeResult DecodePrefix(ReadOnlySpan<byte> source, Span<byte> destination, out bool truncated, CancellationToken cancellationToken)
    {
        PdfFilterChecks.CheckDestination(source, destination, 0);
        cancellationToken.ThrowIfCancellationRequested();
        return DecodeText(source, destination, out truncated, cancellationToken);
    }

    /// <summary>Decodes text into the space available, stopping if the output cannot fit.</summary>
    /// <param name="source">The encoded text.</param>
    /// <param name="destination">The decoded bytes.</param>
    /// <param name="truncated">Whether another decoded byte was available.</param>
    /// <param name="cancellationToken">Cancels between chunks of text.</param>
    /// <returns>The bytes written and conformance of the inspected text.</returns>
    private static PdfTextDecodeResult DecodeText(ReadOnlySpan<byte> source, Span<byte> destination, out bool truncated, CancellationToken cancellationToken)
    {
        var end = source.IndexOf(EndMarker);
        if (end >= 0)
        {
            source = source[..end];
        }

        var state = new HexState(NoDigit, 0, true, false);
        var checkedAt = source.Length;
        while (!source.IsEmpty && !state.Truncated)
        {
            if (checkedAt - source.Length >= ChunkLength)
            {
                cancellationToken.ThrowIfCancellationRequested();
                checkedAt = source.Length;
            }

            source = DecodeRun(source, destination, ref state);
        }

        truncated = state.Truncated || (state.High != NoDigit && state.Written == destination.Length);
        if (state.High == NoDigit || truncated)
        {
            return new(state.Written, state.Conforming);
        }

        destination[state.Written] = (byte)(state.High << DigitBits);
        return new(state.Written + 1, state.Conforming);
    }

    /// <summary>
    /// Decodes the run of digits at the start of the text with the runtime's vectorized converter, then steps over the one
    /// character that ended it. Text is mostly long digit runs between line feeds, so most bytes take the fast path.
    /// </summary>
    /// <param name="source">The unread text.</param>
    /// <param name="destination">The decoded bytes.</param>
    /// <param name="state">The digit waiting for its pair and the bytes written so far.</param>
    /// <returns>The text after the run and the character that ended it.</returns>
    private static ReadOnlySpan<byte> DecodeRun(ReadOnlySpan<byte> source, Span<byte> destination, scoped ref HexState state)
    {
        var digit = Digit(source[0]);
        if (digit == NoDigit)
        {
            state = state with { Conforming = state.Conforming && PdfWhitespace.Contains(source[0]) };
            return source[1..];
        }

        if (state.High != NoDigit)
        {
            if (state.Written == destination.Length)
            {
                state = state with { Truncated = true };
                return [];
            }

            // A digit left over from the last run pairs with the first digit of this one.
            destination[state.Written] = (byte)((state.High << DigitBits) | digit);
            state = state with { High = NoDigit, Written = state.Written + 1 };
            return source[1..];
        }

        var run = source.IndexOfAnyExcept(HexDigits);
        run = run < 0 ? source.Length : run;
        var pairs = run & ~1;
        var target = destination[state.Written..];
        var truncated = pairs / DigitsPerByte > target.Length;
        var digits = truncated ? target.Length * DigitsPerByte : pairs;
        _ = Convert.FromHexString(source[..digits], target, out _, out var written);
        state = new(pairs == run ? NoDigit : Digit(source[pairs]), state.Written + written, state.Conforming, truncated);
        return source[run..];
    }

    /// <summary>Reads one hexadecimal digit.</summary>
    /// <param name="character">The character.</param>
    /// <returns>The digit's value, or -1 for another character.</returns>
    private static int Digit(byte character) => character switch
    {
        >= (byte)'0' and <= (byte)'9' => character - '0',
        >= (byte)'A' and <= (byte)'F' => character - 'A' + TenDigit,
        >= (byte)'a' and <= (byte)'f' => character - 'a' + TenDigit,
        _ => NoDigit,
    };

    /// <summary>The decoding state carried between chunks.</summary>
    /// <param name="High">The digit waiting for its pair, or -1.</param>
    /// <param name="Written">The bytes decoded so far.</param>
    /// <param name="Conforming">Whether the text has held only digits and white space so far.</param>
    /// <param name="Truncated">Whether a complete decoded byte did not fit.</param>
    private readonly record struct HexState(int High, int Written, bool Conforming, bool Truncated);
}
