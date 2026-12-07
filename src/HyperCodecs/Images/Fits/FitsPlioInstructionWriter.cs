// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Appends one PLIO line list directly to the pooled FITS heap.</summary>
internal ref struct FitsPlioInstructionWriter
{
    /// <summary>The operation's heap variable, updated even if encoding later fails.</summary>
    private readonly ref byte[]? _heap;

    /// <summary>The start of this line-list header within the heap.</summary>
    private readonly int _start;

    /// <summary>The first free heap offset.</summary>
    private int _end;

    /// <summary>Initializes a new instance of the <see cref="FitsPlioInstructionWriter"/> struct.</summary>
    /// <param name="heap">The pooled heap owned by the image writer.</param>
    /// <param name="start">The absolute position of the tile in the heap.</param>
    internal FitsPlioInstructionWriter(ref byte[]? heap, int start)
    {
        _heap = ref heap;
        _start = start;
        _heap = FitsTileHeap.EnsureCapacity(_heap, start, FitsPlioFormat.HeaderBytes);
        _end = start + FitsPlioFormat.HeaderBytes;
    }

    /// <summary>Appends an instruction with a 12-bit operand.</summary>
    /// <param name="opcode">The specified line-list instruction.</param>
    /// <param name="operand">The unsigned operand.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Write(FitsPlioOpcode opcode, int operand) => WriteWord(((int)opcode << FitsPlioFormat.DataBits) | operand);

    /// <summary>Sets an absolute level, optionally emitting a single pixel at that level.</summary>
    /// <param name="level">The validated 24-bit label.</param>
    /// <param name="withPoint">Whether to append a one-pixel repeat.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void WriteAbsolute(int level, bool withPoint)
    {
        const int WordBits = sizeof(short) * 8;
        const int SetWord = (int)FitsPlioOpcode.Set << FitsPlioFormat.DataBits;
        const int PointWord = ((int)FitsPlioOpcode.Repeat << FitsPlioFormat.DataBits) | 1;
        const int PointBytes = sizeof(uint) + sizeof(short);
        var target = Reserve(withPoint ? PointBytes : sizeof(uint));
        var low = (uint)(SetWord | (level & FitsPlioFormat.DataMask));
        BinaryPrimitives.WriteUInt32BigEndian(target, (low << WordBits) | (uint)(level >> FitsPlioFormat.DataBits));
        if (!withPoint)
        {
            return;
        }

        BinaryPrimitives.WriteUInt16BigEndian(target[sizeof(uint)..], PointWord);
    }

    /// <summary>Writes the header after the length is known.</summary>
    /// <returns>The line-list byte length.</returns>
    internal readonly int Complete()
    {
        var bytes = _end - _start;
        FitsPlioFormat.WriteHeader(_heap.AsSpan(_start, FitsPlioFormat.HeaderBytes), bytes / sizeof(short));
        return bytes;
    }

    /// <summary>Appends a big-endian line-list word with the reserved high bit clear.</summary>
    /// <param name="word">The encoded word.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteWord(int word) => BinaryPrimitives.WriteUInt16BigEndian(Reserve(sizeof(short)), (ushort)word);

    /// <summary>Advances the output once for a complete instruction sequence.</summary>
    /// <param name="bytes">The number of bytes to append.</param>
    /// <returns>The space for the entire sequence.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Span<byte> Reserve(int bytes)
    {
        var heap = _heap;
        if (heap is null || heap.Length - _end < bytes)
        {
            heap = FitsTileHeap.EnsureCapacity(heap, _end, bytes);
            _heap = heap;
        }

        var target = heap.AsSpan(_end, bytes);
        _end += bytes;
        return target;
    }
}
