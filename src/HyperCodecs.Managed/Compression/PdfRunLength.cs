// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression;

/// <summary>
/// Encodes and decodes the PDF and PostScript RunLength filter (ISO 32000-2, 7.4.5). It is PackBits with the length byte 128
/// ending the data rather than doing nothing.
/// </summary>
public static class PdfRunLength
{
    /// <summary>The length byte that ends the data.</summary>
    private const byte EndOfData = 128;

    /// <summary>The value a repeat length byte is subtracted from.</summary>
    private const int RepeatBase = 257;

    /// <summary>The most bytes one run covers.</summary>
    private const int MaximumRun = 128;

    /// <summary>The fewest equal bytes worth a repeat run; two cost the same as literals and would split a literal run.</summary>
    private const int MinimumRepeat = 3;

    /// <summary>The runs between cancellation checks.</summary>
    private const int CancellationMask = 255;

    /// <summary>Gets an output capacity for <see cref="Encode"/>.</summary>
    /// <param name="sourceLength">The bytes to encode.</param>
    /// <returns>A capacity that fits the runs and end marker.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative or the output would not fit in an array.</exception>
    public static int GetMaximumEncodedLength(int sourceLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceLength);
        var length = (long)sourceLength + ((sourceLength + MaximumRun - 1L) / MaximumRun) + 1;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, (long)Array.MaxLength, nameof(sourceLength));
        return (int)length;
    }

    /// <summary>
    /// Encodes runs: three or more equal bytes become a repeat run of up to 128, other bytes are copied in literal runs of up
    /// to 128, and the data ends with the length byte 128.
    /// </summary>
    /// <param name="source">The bytes.</param>
    /// <param name="destination">The runs, at least <see cref="GetMaximumEncodedLength"/> bytes. It must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels between runs.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the source.</exception>
    public static int Encode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        PdfFilterChecks.CheckDestination(source, destination, GetMaximumEncodedLength(source.Length));
        var written = 0;
        var index = 0;
        var literalStart = 0;
        while (index < source.Length)
        {
            PdfFilterChecks.CheckCancellation(index, CancellationMask, cancellationToken);
            var run = CountRepeats(source[index..]);
            if (run < MinimumRepeat)
            {
                index += run;
                continue;
            }

            written += WriteLiterals(source[literalStart..index], destination[written..]);
            destination[written] = (byte)(RepeatBase - run);
            destination[written + 1] = source[index];
            written += MinimumRepeat - 1;
            index += run;
            literalStart = index;
        }

        written += WriteLiterals(source[literalStart..], destination[written..]);
        destination[written] = EndOfData;
        return written + 1;
    }

    /// <summary>Counts the bytes the runs expand to, stopping at the end marker or where the data is cut short.</summary>
    /// <param name="source">The runs.</param>
    /// <param name="cancellationToken">Cancels between runs.</param>
    /// <returns>The exact capacity <see cref="Decode"/> needs.</returns>
    /// <exception cref="InvalidDataException">The runs expand past the largest array.</exception>
    public static int GetDecodedLength(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        long length = 0;
        var runs = 0;
        var index = 0;
        while (index < source.Length && source[index] != EndOfData)
        {
            PdfFilterChecks.CheckCancellation(runs, CancellationMask, cancellationToken);
            runs++;
            var run = Run(source, index);
            length += run.Count;
            index = run.Next;
        }

        return length <= Array.MaxLength ? (int)length : throw new InvalidDataException("The runs expand past the largest array.");
    }

    /// <summary>Decodes literal and repeat runs up to the end marker. Runs cut short by the end of the data keep the bytes present.</summary>
    /// <param name="source">The runs.</param>
    /// <param name="destination">The bytes, at least <see cref="GetDecodedLength"/>. It must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels between runs.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="ArgumentException">The destination is too short or overlaps the source.</exception>
    public static int Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        PdfFilterChecks.CheckDestination(source, destination, 0);
        return DecodeRuns(source, destination, false, out _, cancellationToken);
    }

    /// <summary>Decodes as many bytes as fit, including the start of a run that crosses the output limit.</summary>
    /// <param name="source">The encoded runs.</param>
    /// <param name="destination">The output limit. It must not overlap the source.</param>
    /// <param name="truncated">Whether another decoded byte would exceed the output limit.</param>
    /// <param name="cancellationToken">Cancels between runs.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">The source overlaps the destination.</exception>
    public static int DecodePrefix(ReadOnlySpan<byte> source, Span<byte> destination, out bool truncated, CancellationToken cancellationToken)
    {
        PdfFilterChecks.CheckDestination(source, destination, 0);
        cancellationToken.ThrowIfCancellationRequested();
        return DecodeRuns(source, destination, true, out truncated, cancellationToken);
    }

    /// <summary>Expands runs using the caller's destination policy.</summary>
    /// <param name="source">The encoded runs.</param>
    /// <param name="destination">The output buffer.</param>
    /// <param name="allowPartial">Whether a run can be cut short at the output limit.</param>
    /// <param name="truncated">Whether the output limit was exceeded.</param>
    /// <param name="cancellationToken">Cancels between runs.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">The next run exceeds the destination and partial runs are not allowed.</exception>
    private static int DecodeRuns(ReadOnlySpan<byte> source, Span<byte> destination, bool allowPartial, out bool truncated, CancellationToken cancellationToken)
    {
        truncated = false;
        var written = 0;
        var runs = 0;
        var index = 0;
        while (index < source.Length && source[index] != EndOfData)
        {
            PdfFilterChecks.CheckCancellation(runs, CancellationMask, cancellationToken);
            runs++;
            var run = Run(source, index);
            if (run.Count > destination.Length - written)
            {
                if (!allowPartial)
                {
                    throw new ArgumentException("The destination is shorter than the decoded runs.", nameof(destination));
                }

                WriteRun(source, index, run.Repeated, destination[written..]);
                truncated = true;
                return destination.Length;
            }

            WriteRun(source, index, run.Repeated, destination.Slice(written, run.Count));

            written += run.Count;
            index = run.Next;
        }

        return written;
    }

    /// <summary>Writes the part of a run that fits in its output span.</summary>
    /// <param name="source">The encoded runs.</param>
    /// <param name="index">The index of the run header.</param>
    /// <param name="repeated">Whether the payload byte is repeated.</param>
    /// <param name="destination">Exactly the bytes to write.</param>
    private static void WriteRun(ReadOnlySpan<byte> source, int index, bool repeated, Span<byte> destination)
    {
        if (repeated)
        {
            destination.Fill(source[index + 1]);
        }
        else
        {
            source.Slice(index + 1, destination.Length).CopyTo(destination);
        }
    }

    /// <summary>Reads the run that starts at a length byte.</summary>
    /// <param name="source">The runs.</param>
    /// <param name="index">The length byte's position.</param>
    /// <returns>The bytes the run gives and where the next run starts.</returns>
    private static RunLengthRun Run(ReadOnlySpan<byte> source, int index)
    {
        var length = source[index];
        var available = source.Length - index - 1;
        if (length < EndOfData)
        {
            var count = Math.Min(length + 1, available);
            return new(count, false, index + 1 + count);
        }

        // A repeat run with no byte left to repeat gives nothing.
        return available > 0 ? new(RepeatBase - length, true, index + MinimumRepeat - 1) : new(0, false, source.Length);
    }

    /// <summary>Counts equal bytes at the start of a span, up to the longest run.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The count, from 1 to 128.</returns>
    private static int CountRepeats(ReadOnlySpan<byte> data)
    {
        if (data.Length < MinimumRepeat - 1 || data[1] != data[0])
        {
            return 1;
        }

        var window = data[..Math.Min(MaximumRun, data.Length)];
        var end = window.IndexOfAnyExcept(window[0]);
        return end < 0 ? window.Length : end;
    }

    /// <summary>Writes bytes as literal runs.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="destination">The space to write to.</param>
    /// <returns>The bytes written.</returns>
    private static int WriteLiterals(ReadOnlySpan<byte> bytes, Span<byte> destination)
    {
        var written = 0;
        while (!bytes.IsEmpty)
        {
            var count = Math.Min(MaximumRun, bytes.Length);
            destination[written] = (byte)(count - 1);
            bytes[..count].CopyTo(destination[(written + 1)..]);
            written += count + 1;
            bytes = bytes[count..];
        }

        return written;
    }

    /// <summary>One run.</summary>
    /// <param name="Count">The bytes the run gives.</param>
    /// <param name="Repeated">Whether it repeats one byte.</param>
    /// <param name="Next">Where the next run starts.</param>
    private readonly record struct RunLengthRun(int Count, bool Repeated, int Next);
}
