// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Measures or writes BI_RLE8 commands for one scanline.</summary>
internal static class BmpRunLength8Packets
{
    /// <summary>The smallest count available to absolute mode after the escape codes.</summary>
    private const int MinimumAbsoluteCount = 3;

    /// <summary>Measures a row and writes its commands when an output writer is supplied.</summary>
    /// <param name="source">One scanline of palette indices.</param>
    /// <param name="destination">The output writer, or null to measure only.</param>
    /// <param name="cancellationToken">Cancels packet construction.</param>
    /// <returns>The number of command bytes, excluding the end-of-line marker.</returns>
    internal static int RunRow(ReadOnlySpan<byte> source, IBufferWriter<byte>? destination, CancellationToken cancellationToken)
    {
        var total = 0;
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packet = SelectPacket(source[..Math.Min(source.Length, byte.MaxValue)]);
            var byteCount = packet.ByteCount;
            if (destination is not null)
            {
                WritePacket(source[..packet.Count], packet.Repeated, destination.GetSpan(byteCount)[..byteCount]);
                destination.Advance(byteCount);
            }

            total += byteCount;
            source = source[packet.Count..];
        }

        return total;
    }

    /// <summary>Writes the end-of-line or end-of-bitmap command.</summary>
    /// <param name="destination">The command writer.</param>
    /// <param name="escape">Zero for end-of-line or one for end-of-bitmap.</param>
    internal static void WriteEscape(IBufferWriter<byte> destination, byte escape)
    {
        var bytes = destination.GetSpan(sizeof(ushort));
        bytes[0] = 0;
        bytes[1] = escape;
        destination.Advance(sizeof(ushort));
    }

    /// <summary>Chooses a repeated colour or a literal sequence ending before the next repeat.</summary>
    /// <param name="source">At least one byte and no more than one packet can hold.</param>
    /// <returns>The number and kind of source samples consumed.</returns>
    private static Packet SelectPacket(ReadOnlySpan<byte> source)
    {
        if (source.Length == 1)
        {
            return new(1, Repeated: true);
        }

        if (source[0] == source[1])
        {
            var firstDifferent = source.IndexOfAnyExcept(source[0]);
            return new(firstDifferent < 0 ? source.Length : firstDifferent, Repeated: true);
        }

        return new(CountLiterals(source), Repeated: false);
    }

    /// <summary>Finds the first repeated pair without reading past the scanline.</summary>
    /// <param name="source">The bounded part of the scanline.</param>
    /// <returns>The number of bytes before the first repeated pair.</returns>
    private static int CountLiterals(ReadOnlySpan<byte> source)
    {
        var adjacent = source.Length - 1;
        var offset = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var data = ref MemoryMarshal.GetReference(source);
            for (; offset <= adjacent - Vector128<byte>.Count; offset += Vector128<byte>.Count)
            {
                var left = Vector128.LoadUnsafe(ref data, (nuint)offset);
                var right = Vector128.LoadUnsafe(ref data, (nuint)(offset + 1));
                var equal = Vector128.Equals(left, right).ExtractMostSignificantBits();
                if (equal != 0)
                {
                    return offset + BitOperations.TrailingZeroCount(equal);
                }
            }
        }

        while (offset < adjacent && source[offset] != source[offset + 1])
        {
            offset++;
        }

        return offset == adjacent ? source.Length : offset;
    }

    /// <summary>Writes a measured encoded or absolute packet without using reserved escape values.</summary>
    /// <param name="source">Only the samples consumed by the packet.</param>
    /// <param name="repeated">Whether all consumed samples have the same colour.</param>
    /// <param name="destination">Exactly the measured number of output bytes.</param>
    private static void WritePacket(ReadOnlySpan<byte> source, bool repeated, Span<byte> destination)
    {
        if (repeated)
        {
            destination[0] = (byte)source.Length;
            destination[1] = source[0];
            return;
        }

        // Bitmap Compression, absolute mode: counts 0 through 2 are escapes, and odd runs need a zero pad.
        if (source.Length >= MinimumAbsoluteCount)
        {
            destination[0] = 0;
            destination[1] = (byte)source.Length;
            source.CopyTo(destination[sizeof(ushort)..]);
            destination[(sizeof(ushort) + source.Length)..].Clear();
            return;
        }

        for (var offset = 0; offset < destination.Length; offset += sizeof(ushort))
        {
            destination[offset] = 1;
            destination[offset + 1] = source[offset / sizeof(ushort)];
        }
    }

    /// <summary>A measured RLE8 packet before it is serialized.</summary>
    /// <param name="Count">The number of source pixels that this packet consumes.</param>
    /// <param name="Repeated">Whether the packet represents repetitions of a single index.</param>
    private readonly record struct Packet(int Count, bool Repeated)
    {
        /// <summary>Gets the serialized size including word-alignment padding.</summary>
        internal int ByteCount => Repeated ? sizeof(ushort) : AbsoluteByteCount(Count);

        /// <summary>Accounts for short literal runs that must use encoded mode.</summary>
        /// <param name="count">The number of consecutive literal indices.</param>
        /// <returns>The number of bytes used by the commands.</returns>
        private static int AbsoluteByteCount(int count) =>
            count < MinimumAbsoluteCount ? count * sizeof(ushort) : sizeof(ushort) + count + (count & 1);
    }
}
