// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression;

/// <summary>
/// Encodes and decodes PackBits rows as TIFF 6.0 section 9 defines them: no run crosses a row, and the length byte 128 does
/// nothing. PDF's RunLength filter is the same scheme with 128 ending the data; see <see cref="PdfRunLength"/>.
/// </summary>
public static class PackBits
{
    /// <summary>The maximum number of bytes described by a packet.</summary>
    private const int MaximumRun = sbyte.MaxValue + 1;

    /// <summary>The packet size for a repeat command and its byte.</summary>
    private const int RepeatBytes = sizeof(ushort);

    /// <summary>Gets the longest possible encoding of some rows, for sizing the destination of <see cref="Encode"/>.</summary>
    /// <param name="sourceLength">The bytes in all rows.</param>
    /// <param name="rowBytes">The bytes in one row.</param>
    /// <returns>A capacity that fits the encoded rows.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The lengths are negative, not whole rows, or too large for an array.</exception>
    public static int GetMaximumEncodedLength(int sourceLength, int rowBytes)
    {
        CheckRows(sourceLength, rowBytes);

        // The costliest pattern is a one-byte literal before a two-byte repeat, four bytes for three, and a row can end
        // with a one-byte literal costing two.
        var bytes = (long)sourceLength;
        var length = bytes + ((bytes + RepeatBytes) / RepeatBytes) + (bytes / rowBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, (long)Array.MaxLength, nameof(sourceLength));
        return (int)length;
    }

    /// <summary>Encodes rows without letting a packet cross from one row to the next.</summary>
    /// <param name="source">The rows, one after another.</param>
    /// <param name="rowBytes">The bytes in one row.</param>
    /// <param name="destination">The packets, or empty to only count them.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <returns>The encoded length, written or counted.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The source is not whole rows.</exception>
    /// <exception cref="ArgumentException">The destination is not empty and is too short for the packets, or overlaps the source.</exception>
    public static int Encode(ReadOnlySpan<byte> source, int rowBytes, Span<byte> destination, CancellationToken cancellationToken)
    {
        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The destination must not overlap the source.", nameof(destination));
        }

        CheckRows(source.Length, rowBytes);
        var written = 0;
        while (!source.IsEmpty)
        {
            written = WriteRow(source[..rowBytes], destination, written, cancellationToken);
            source = source[rowBytes..];
        }

        return written;
    }

    /// <summary>Expands packets into rows, without letting a run cross from one row to the next.</summary>
    /// <param name="source">The packets.</param>
    /// <param name="destination">The rows; its length is the rows times the bytes in each.</param>
    /// <param name="rows">The number of rows.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <exception cref="ArgumentOutOfRangeException">The rows are not positive or do not divide the destination evenly.</exception>
    /// <exception cref="InvalidDataException">A run is cut short, crosses a row, or data other than no-op bytes follows the last row.</exception>
    public static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, int rows, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        ArgumentOutOfRangeException.ThrowIfNotEqual(destination.Length % rows, 0, nameof(rows));
        var rowBytes = destination.Length / rows;
        for (var row = 0; row < rows; row++)
        {
            var remaining = destination.Slice(row * rowBytes, rowBytes);
            while (!remaining.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadRun(ref source, ref remaining);
            }
        }

        foreach (var filler in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (filler != unchecked((byte)sbyte.MinValue))
            {
                throw new InvalidDataException("PackBits data continues after its final row.");
            }
        }
    }

    /// <summary>Consumes one literal block, repeated byte, or no-op code.</summary>
    /// <param name="source">The unread packets.</param>
    /// <param name="output">The unwritten bytes in the current row.</param>
    /// <exception cref="InvalidDataException">The run is cut short or passes the end of the row.</exception>
    private static void ReadRun(ref ReadOnlySpan<byte> source, ref Span<byte> output)
    {
        if (source.IsEmpty)
        {
            throw new InvalidDataException("A PackBits run is cut short.");
        }

        var command = (sbyte)source[0];
        source = source[1..];
        if (command == sbyte.MinValue)
        {
            return;
        }

        var repeated = command < 0;
        var count = Math.Abs((int)command) + 1;
        var consumed = repeated ? 1 : count;
        if (count > output.Length || consumed > source.Length)
        {
            throw new InvalidDataException("A PackBits run passes the end of the data or of its row.");
        }

        if (repeated)
        {
            output[..count].Fill(source[0]);
        }
        else
        {
            source[..count].CopyTo(output);
        }

        source = source[consumed..];
        output = output[count..];
    }

    /// <summary>Plans and writes the packets of one row.</summary>
    /// <param name="row">The row.</param>
    /// <param name="destination">The packets, or empty to only count them.</param>
    /// <param name="written">The bytes used by earlier rows.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <returns>The encoded length including the row.</returns>
    /// <exception cref="ArgumentException">The destination is too short for the packets.</exception>
    private static int WriteRow(ReadOnlySpan<byte> row, Span<byte> destination, int written, CancellationToken cancellationToken)
    {
        while (!row.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var repeated = StartsRepeat(row);
            var count = repeated ? RepeatLength(row) : LiteralLength(row);
            var encodedLength = repeated ? RepeatBytes : count + 1;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(encodedLength, Array.MaxLength - written);
            if (!destination.IsEmpty)
            {
                if (encodedLength > destination.Length - written)
                {
                    throw new ArgumentException("The destination is too short for the packets.", nameof(destination));
                }

                WritePacket(row[..count], destination[written..], repeated);
            }

            written += encodedLength;
            row = row[count..];
        }

        return written;
    }

    /// <summary>Returns whether the next two bytes match.</summary>
    /// <param name="source">The bytes.</param>
    /// <returns>Whether a repeat starts here.</returns>
    private static bool StartsRepeat(ReadOnlySpan<byte> source) => source.Length >= RepeatBytes && source[0] == source[1];

    /// <summary>Finds a repeat packet's length with the runtime's vectorized scan.</summary>
    /// <param name="source">The bytes, starting with a repeat.</param>
    /// <returns>A run length up to 128.</returns>
    private static int RepeatLength(ReadOnlySpan<byte> source)
    {
        var limit = Math.Min(source.Length, MaximumRun);
        var next = source[..limit].IndexOfAnyExcept(source[0]);
        return next < 0 ? limit : next;
    }

    /// <summary>Finds the next literal run, keeping two-byte repeats between literals inside it.</summary>
    /// <param name="source">The bytes, starting with a literal.</param>
    /// <returns>A literal length up to 128.</returns>
    private static int LiteralLength(ReadOnlySpan<byte> source)
    {
        var limit = Math.Min(source.Length, MaximumRun);
        for (var index = 1; index < limit; index++)
        {
            var remaining = source[index..];
            if (StartsRepeat(remaining) && EndsLiteral(remaining))
            {
                return index;
            }
        }

        return limit;
    }

    /// <summary>Identifies repeats worth their own packet.</summary>
    /// <param name="source">The bytes, starting with at least two equal bytes.</param>
    /// <returns>Whether the repeat is longer than a pair or ends the row.</returns>
    private static bool EndsLiteral(ReadOnlySpan<byte> source) =>
        source.Length == RepeatBytes || StartsRepeat(source[1..]) || StartsRepeat(source[RepeatBytes..]);

    /// <summary>Writes one packet.</summary>
    /// <param name="data">The bytes in the packet.</param>
    /// <param name="output">The output, starting at the packet's length byte.</param>
    /// <param name="repeated">Whether the packet repeats one byte.</param>
    private static void WritePacket(ReadOnlySpan<byte> data, Span<byte> output, bool repeated)
    {
        if (repeated)
        {
            output[0] = unchecked((byte)(1 - data.Length));
            output[1] = data[0];
            return;
        }

        output[0] = (byte)(data.Length - 1);
        data.CopyTo(output[1..]);
    }

    /// <summary>Checks that a length is whole rows.</summary>
    /// <param name="sourceLength">The bytes in all rows.</param>
    /// <param name="rowBytes">The bytes in one row.</param>
    /// <exception cref="ArgumentOutOfRangeException">The lengths are negative or not whole rows.</exception>
    private static void CheckRows(int sourceLength, int rowBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceLength);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowBytes);
        ArgumentOutOfRangeException.ThrowIfNotEqual(sourceLength % rowBytes, 0, nameof(sourceLength));
    }
}
