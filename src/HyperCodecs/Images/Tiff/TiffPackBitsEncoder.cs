// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Encodes byte-oriented PackBits packets under TIFF 6.0 section 9.</summary>
internal static class TiffPackBitsEncoder
{
    /// <summary>The maximum number of bytes described by a PackBits packet.</summary>
    private const int MaximumRun = sbyte.MaxValue + 1;

    /// <summary>The packet size for a repeat command and its byte.</summary>
    private const int RepeatBytes = sizeof(ushort);

    /// <summary>Writes or sizes a complete strip without allowing a packet to cross a scanline.</summary>
    /// <param name="source">The complete packed rows in the strip.</param>
    /// <param name="rowBytes">The number of bytes in one row.</param>
    /// <param name="destination">The pre-sized strip buffer, or empty for sizing.</param>
    /// <param name="cancellationToken">Cancels packet encoding.</param>
    /// <returns>The encoded length.</returns>
    internal static int Encode(ReadOnlySpan<byte> source, int rowBytes, Span<byte> destination, CancellationToken cancellationToken)
    {
        var written = 0;
        while (!source.IsEmpty)
        {
            var row = source[..rowBytes];
            written = WriteRow(row, destination, written, cancellationToken);
            source = source[rowBytes..];
        }

        return written;
    }

    /// <summary>Plans and emits the packets of one scanline.</summary>
    /// <param name="row">The raw row bytes.</param>
    /// <param name="destination">The pre-sized strip buffer, or empty for sizing.</param>
    /// <param name="written">The bytes used by preceding rows.</param>
    /// <param name="cancellationToken">Cancels between PackBits packets.</param>
    /// <returns>The total strip length including the row.</returns>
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
                WritePacket(row[..count], destination[written..], repeated);
            }

            written += encodedLength;
            row = row[count..];
        }

        return written;
    }

    /// <summary>Returns whether the next two bytes match.</summary>
    /// <param name="source">The unencoded bytes.</param>
    /// <returns>Whether at least two bytes begin a repeat.</returns>
    private static bool StartsRepeat(ReadOnlySpan<byte> source) => source.Length >= RepeatBytes && source[0] == source[1];

    /// <summary>Finds a repeat packet's length with the runtime's vectorized scan.</summary>
    /// <param name="source">The unencoded bytes beginning with a repeat.</param>
    /// <returns>A run length up to 128.</returns>
    private static int RepeatLength(ReadOnlySpan<byte> source)
    {
        var limit = Math.Min(source.Length, MaximumRun);
        var next = source[..limit].IndexOfAnyExcept(source[0]);
        return next < 0 ? limit : next;
    }

    /// <summary>Finds the next literal run, including two-byte repeats bracketed by literals.</summary>
    /// <param name="source">The unencoded bytes beginning with a literal.</param>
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

    /// <summary>Identifies repeats that benefit from a separate packet.</summary>
    /// <param name="source">The bytes beginning with at least two equal bytes.</param>
    /// <returns>Whether the repeat is more than a pair or lacks a following literal.</returns>
    private static bool EndsLiteral(ReadOnlySpan<byte> source) =>
        source.Length == RepeatBytes || StartsRepeat(source[1..]) || StartsRepeat(source[RepeatBytes..]);

    /// <summary>Writes one PackBits packet.</summary>
    /// <param name="data">The source bytes in the packet.</param>
    /// <param name="output">The output starting at the packet control byte.</param>
    /// <param name="repeated">Whether the packet uses a single repeated byte.</param>
    private static void WritePacket(ReadOnlySpan<byte> data, Span<byte> output, bool repeated)
    {
        if (repeated)
        {
            output[0] = unchecked((byte)(1 - data.Length));
            output[1] = data[0];
        }
        else
        {
            output[0] = (byte)(data.Length - 1);
            data.CopyTo(output[1..]);
        }
    }
}
