// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Dng;

/// <summary>Widens native-order sensor samples without per-pixel placement overhead.</summary>
internal static class DngSampleWidening
{
    /// <summary>Attempts to unpack a byte or native-order word row to 32-bit samples.</summary>
    /// <param name="source">The encoded row, including any padding beyond the visible pixels.</param>
    /// <param name="output">The destination for the visible samples.</param>
    /// <param name="bits">The precision of each encoded sample.</param>
    /// <param name="littleEndian">Whether whole-word samples are little-endian.</param>
    /// <returns>Whether this path handled the sample precision and byte order.</returns>
    internal static bool TryWrite(ReadOnlySpan<byte> source, Span<uint> output, int bits, bool littleEndian)
    {
        const int WordBits = DngRaw.ByteBits * sizeof(ushort);
        const int DoubleWordBits = DngRaw.ByteBits * sizeof(uint);
        switch (bits)
        {
            case DngRaw.ByteBits:
            {
                WriteBytes(source, output);
                return true;
            }

            case WordBits when littleEndian == BitConverter.IsLittleEndian:
            {
                WriteWords(MemoryMarshal.Cast<byte, ushort>(source), output);
                return true;
            }

            case DoubleWordBits when littleEndian == BitConverter.IsLittleEndian:
            {
                MemoryMarshal.Cast<byte, uint>(source)[..output.Length].CopyTo(output);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Widens one row of 16-bit samples to 32-bit values.</summary>
    /// <param name="source">The native-order 16-bit input samples.</param>
    /// <param name="output">The destination for the visible samples.</param>
    internal static void WriteWords(ReadOnlySpan<ushort> source, Span<uint> output)
    {
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var end = output.Length - Vector<ushort>.Count;
            for (; index <= end; index += Vector<ushort>.Count)
            {
                WriteWordVector(new(source[index..]), output[index..]);
            }
        }

        for (; index < output.Length; index++)
        {
            output[index] = source[index];
        }
    }

    /// <summary>Widens one row of byte samples to 32-bit values.</summary>
    /// <param name="source">The input bytes in stored order.</param>
    /// <param name="output">The destination for the visible samples.</param>
    private static void WriteBytes(ReadOnlySpan<byte> source, Span<uint> output)
    {
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var end = output.Length - Vector<byte>.Count;
            for (; index <= end; index += Vector<byte>.Count)
            {
                Vector.Widen(new Vector<byte>(source[index..]), out var lower, out var upper);
                WriteWordVector(lower, output[index..]);
                WriteWordVector(upper, output[(index + Vector<ushort>.Count)..]);
            }
        }

        for (; index < output.Length; index++)
        {
            output[index] = source[index];
        }
    }

    /// <summary>Writes the two 32-bit vectors widened from a 16-bit vector.</summary>
    /// <param name="words">The native-order 16-bit samples.</param>
    /// <param name="output">The span starting at the first destination sample.</param>
    private static void WriteWordVector(Vector<ushort> words, Span<uint> output)
    {
        Vector.Widen(words, out var lower, out var upper);
        lower.CopyTo(output);
        upper.CopyTo(output[Vector<uint>.Count..]);
    }
}
