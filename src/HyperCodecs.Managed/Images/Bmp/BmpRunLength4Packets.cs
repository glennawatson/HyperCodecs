// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Bmp;

/// <summary>Measures or writes BI_RLE4 commands for one scanline.</summary>
internal static class BmpRunLength4Packets
{
    /// <summary>The first available absolute count after the escape commands.</summary>
    private const int MinimumAbsoluteCount = 3;

    /// <summary>Measures a row and writes its packets if a writer is supplied.</summary>
    /// <param name="source">One row of unpacked indices.</param>
    /// <param name="destination">The writer, or null to measure without writing.</param>
    /// <param name="cancellationToken">Cancels packet construction.</param>
    /// <returns>The byte count of the packets.</returns>
    internal static int RunRow(ReadOnlySpan<byte> source, IBufferWriter<byte>? destination, CancellationToken cancellationToken)
    {
        var total = 0;
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var window = source[..Math.Min(source.Length, byte.MaxValue)];
            var run = AlternatingCount(window);
            var count = run >= MinimumAbsoluteCount ? run : LiteralCount(window);
            var encoded = count == run || count < MinimumAbsoluteCount;
            var literalBytes = encoded ? 0 : BmpIndexRows.PackedLength(count, BmpHeader.NibbleDepth);
            var bytes = sizeof(ushort) + literalBytes + (literalBytes & 1);
            if (destination is not null)
            {
                WritePacket(window[..count], destination.GetSpan(bytes)[..bytes], literalBytes);
                destination.Advance(bytes);
            }

            total += bytes;
            source = source[count..];
        }

        return total;
    }

    /// <summary>Counts indices that alternate between the first two colours, including equal colours.</summary>
    /// <param name="source">The bounded part of the scanline.</param>
    /// <returns>The length of the repeating pair.</returns>
    private static int AlternatingCount(ReadOnlySpan<byte> source)
    {
        var count = Math.Min(source.Length, sizeof(ushort));
        while (count < source.Length && source[count] == source[count - sizeof(ushort)])
        {
            count++;
        }

        return count;
    }

    /// <summary>Counts indices until the next alternating sequence starts.</summary>
    /// <param name="source">The bounded part of the scanline.</param>
    /// <returns>The number of literal indices.</returns>
    private static int LiteralCount(ReadOnlySpan<byte> source)
    {
        for (var index = 1; index < source.Length - sizeof(ushort); index++)
        {
            if (source[index] == source[index + sizeof(ushort)])
            {
                return index;
            }
        }

        return source.Length;
    }

    /// <summary>Writes a repeating pair or a word-aligned literal packet.</summary>
    /// <param name="source">The indices in the packet.</param>
    /// <param name="destination">The storage for the command.</param>
    /// <param name="literalBytes">The unpadded literal length, or zero for encoded mode.</param>
    private static void WritePacket(ReadOnlySpan<byte> source, Span<byte> destination, int literalBytes)
    {
        if (literalBytes == 0)
        {
            destination[0] = (byte)source.Length;
            destination[1] = (byte)((source[0] << BmpHeader.NibbleDepth) | (source.Length == 1 ? 0 : source[1]));
            return;
        }

        destination[0] = 0;
        destination[1] = (byte)source.Length;
        BmpIndexRows.Pack(source, destination.Slice(sizeof(ushort), literalBytes), BmpHeader.NibbleDepth);
        destination[(sizeof(ushort) + literalBytes)..].Clear();
    }
}
