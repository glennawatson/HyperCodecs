// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs;

/// <summary>Updates the CABAC registers shared by the stack and persistent slice decoders.</summary>
internal static class CabacArithmetic
{
    /// <summary>Bounds a context byte to its probability state and most probable symbol.</summary>
    internal const int ContextMask = 0x7F;

    /// <summary>The number of bits in a byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The fewest lookahead bits that can cover a renormalization.</summary>
    internal const int MinimumExtra = 8;

    /// <summary>The initial offset width in bits.</summary>
    private const int OffsetBits = 9;

    /// <summary>The initial interval range.</summary>
    private const int InitialRange = 510;

    /// <summary>The leading zeros of the minimum normalized range, 256.</summary>
    private const int LeadingZerosAtMinimum = 23;

    /// <summary>The shift that finds the quantized range index.</summary>
    private const int RangeIndexShift = 6;

    /// <summary>The mask of the quantized range index.</summary>
    private const int RangeIndexMask = 3;

    /// <summary>The amount to subtract before testing a terminating bin.</summary>
    private const int TerminateRange = 2;

    /// <summary>The shift from a bit index to its byte index.</summary>
    private const int ByteShift = 3;

    /// <summary>The mask for the bit index within a byte.</summary>
    private const int BitMask = ByteBits - 1;

    /// <summary>The shift that extracts the probability state from a context.</summary>
    private const int RowShift = 1;

    /// <summary>The shift that scales the probability state by four table entries.</summary>
    private const int RowEntriesShift = 2;

    /// <summary>The bytes loaded at a time.</summary>
    private const int LoadBytes = sizeof(uint);

    /// <summary>The bits loaded at a time.</summary>
    private const int LoadBits = LoadBytes * ByteBits;

    /// <summary>The bytes read at the start, including the offset and its lookahead.</summary>
    private const int StartBytes = LoadBytes + 1;

    /// <summary>The bits read at the start.</summary>
    private const int StartBits = StartBytes * ByteBits;

    /// <summary>Initializes the offset and lookahead at a slice or PCM restart position.</summary>
    /// <param name="data">The bounded slice data.</param>
    /// <param name="bitPosition">The first arithmetic-coded bit.</param>
    /// <returns>The reset interval and the first buffered bits.</returns>
    internal static CabacRegisters Start(ReadOnlySpan<byte> data, long bitPosition)
    {
        var first = (int)(bitPosition >> ByteShift);
        var skip = (int)bitPosition & BitMask;
        ulong word = 0;
        for (var index = 0; index < StartBytes; index++)
        {
            word = (word << ByteBits) | (uint)ByteAt(data, first + index);
        }

        return new(word & ((1UL << (StartBits - skip)) - 1), InitialRange, StartBits - skip - OffsetBits, ((long)first * ByteBits) + StartBits);
    }

    /// <summary>Looks up the width of the interval for the least probable symbol.</summary>
    /// <param name="context">The masked probability context.</param>
    /// <param name="range">The current interval width.</param>
    /// <returns>The least probable interval width.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int LeastProbableRange(int context, int range) =>
        CabacTables.RangeLeastProbableSymbol[((context >> RowShift) << RowEntriesShift) + ((range >> RangeIndexShift) & RangeIndexMask)];

    /// <summary>Updates the interval for an equiprobable bin without loading more input.</summary>
    /// <param name="registers">The caller's arithmetic state.</param>
    /// <returns>The decoded bin.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Bypass(ref CabacRegisters registers)
    {
        var extra = registers.Extra - 1;
        var scaled = (ulong)registers.Range << extra;
        if (registers.Value < scaled)
        {
            registers = registers with { Extra = extra };
            return 0;
        }

        registers = registers with { Extra = extra, Value = registers.Value - scaled };
        return 1;
    }

    /// <summary>Decodes the terminating bin and normalizes the interval when decoding continues.</summary>
    /// <param name="data">The bounded slice data.</param>
    /// <param name="registers">The caller's arithmetic state.</param>
    /// <returns>1 if arithmetic decoding ended; otherwise, 0.</returns>
    internal static int Terminate(ReadOnlySpan<byte> data, ref CabacRegisters registers)
    {
        var range = registers.Range - TerminateRange;
        registers = registers with { Range = range };
        if (registers.Value >= (ulong)range << registers.Extra)
        {
            return 1;
        }

        if (Renormalize(ref registers))
        {
            Load(data, ref registers);
        }

        return 0;
    }

    /// <summary>Widens the interval without reading input.</summary>
    /// <param name="registers">The caller's arithmetic state.</param>
    /// <returns>Whether the lookahead needs more data.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Renormalize(ref CabacRegisters registers)
    {
        // The range is below 512, so the shift is zero when the interval needs no widening.
        var shift = BitOperations.LeadingZeroCount((uint)registers.Range) - LeadingZerosAtMinimum;
        var extra = registers.Extra - shift;
        registers = registers with { Range = registers.Range << shift, Extra = extra };
        return extra < MinimumExtra;
    }

    /// <summary>Loads the next 32 bits, treating bytes past the end of the slice as zero.</summary>
    /// <param name="data">The bounded slice data.</param>
    /// <param name="registers">The caller's arithmetic state.</param>
    internal static void Load(ReadOnlySpan<byte> data, ref CabacRegisters registers)
    {
        var index = (int)(registers.Loaded >> ByteShift);
        uint word;
        if (index + LoadBytes <= data.Length)
        {
            word = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(index, LoadBytes));
        }
        else
        {
            word = 0;
            for (var offset = 0; offset < LoadBytes; offset++)
            {
                word = (word << ByteBits) | (uint)ByteAt(data, index + offset);
            }
        }

        registers = registers with
        {
            Value = (registers.Value << LoadBits) | word,
            Extra = registers.Extra + LoadBits,
            Loaded = registers.Loaded + LoadBits,
        };
    }

    /// <summary>Returns zero for bytes past the end of a slice.</summary>
    /// <param name="data">The bounded slice data.</param>
    /// <param name="index">The byte position.</param>
    /// <returns>The byte with zero padding after the slice.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ByteAt(ReadOnlySpan<byte> data, int index) => (uint)index < (uint)data.Length ? data[index] : 0;
}
