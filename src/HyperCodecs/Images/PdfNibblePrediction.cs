// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Filters pairs of consecutive four-bit grayscale components.</summary>
internal static class PdfNibblePrediction
{
    /// <summary>The width of one grayscale component.</summary>
    internal const int NibbleBits = 4;

    /// <summary>The number of complete grayscale components per byte.</summary>
    internal const int SamplesPerByte = 2;

    /// <summary>The mask for one grayscale component.</summary>
    private const byte Nibble = 0x0F;

    /// <summary>Moves prefix sums forward by one byte, filling emptied lanes with zero.</summary>
    private static readonly Vector128<byte> Previous = Vector128.Create((byte)0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E);

    /// <summary>Moves prefix sums forward by two bytes.</summary>
    private static readonly Vector128<byte> ShiftTwo = Vector128.Create((byte)0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D);

    /// <summary>Moves prefix sums forward by four bytes.</summary>
    private static readonly Vector128<byte> ShiftFour = Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B);

    /// <summary>Moves prefix sums forward by eight bytes.</summary>
    private static readonly Vector128<byte> ShiftEight = Vector128.Create((byte)0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07);

    /// <summary>Transforms all complete nibble pairs and preserves a final padding nibble.</summary>
    /// <param name="source">The original row or the encoded row aliased with <paramref name="target"/>.</param>
    /// <param name="target">Receives the encoded or decoded row.</param>
    /// <param name="complete">The number of bytes with two real samples.</param>
    /// <param name="decode">Whether to reconstruct grayscale samples.</param>
    /// <param name="cancellationToken">Cancels between sample batches.</param>
    internal static void Transform(ReadOnlySpan<byte> source, Span<byte> target, int complete, bool decode, CancellationToken cancellationToken)
    {
        var vectorEnd = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            vectorEnd = decode ? DecodeVectors(target[..complete], cancellationToken) : EncodeVectors(source[..complete], target, cancellationToken);
        }

        var previous = vectorEnd == 0 ? 0 : (decode ? target[vectorEnd - 1] : source[vectorEnd - 1]) & Nibble;
        for (var index = vectorEnd; index < complete; index++)
        {
            CheckCancellation(index, cancellationToken);
            var value = source[index];
            var low = value & Nibble;
            var high = value >> NibbleBits;
            if (decode)
            {
                high += previous;
                low += high;
                previous = low & Nibble;
            }
            else
            {
                var oldLow = low;
                low -= high;
                high -= previous;
                previous = oldLow;
            }

            target[index] = (byte)(((high & Nibble) << NibbleBits) | (low & Nibble));
        }

        if (complete == source.Length)
        {
            return;
        }

        var last = source[complete];
        var sample = (last >> NibbleBits) + (decode ? previous : -previous);
        target[complete] = (byte)(((sample & Nibble) << NibbleBits) | (last & Nibble));
    }

    /// <summary>Subtracts both previous nibbles of each byte block.</summary>
    /// <param name="source">The complete sample pairs.</param>
    /// <param name="target">Receives the encoded sample pairs.</param>
    /// <param name="cancellationToken">Cancels between sample batches.</param>
    /// <returns>The number of bytes filtered.</returns>
    private static int EncodeVectors(ReadOnlySpan<byte> source, Span<byte> target, CancellationToken cancellationToken)
    {
        ref var input = ref MemoryMarshal.GetReference(source);
        ref var output = ref MemoryMarshal.GetReference(target);
        var mask = Vector128.Create(Nibble);
        var carry = Vector128<byte>.Zero;
        var width = Vector128<byte>.Count;
        var index = 0;
        for (; index <= source.Length - width; index += width)
        {
            CheckCancellation(index, cancellationToken);
            var bytes = Vector128.LoadUnsafe(ref input, (nuint)index);
            var high = Vector128.ShiftRightLogical(bytes, NibbleBits);
            var low = bytes & mask;
            var neighbours = Vector128.Shuffle(low, Previous) | carry;
            carry = Vector128.CreateScalar(low.GetElement(width - 1));
            var packed = Vector128.ShiftLeft((high - neighbours) & mask, NibbleBits) | ((low - high) & mask);
            packed.StoreUnsafe(ref output, (nuint)index);
        }

        return index;
    }

    /// <summary>Reconstructs complete byte blocks using prefix sums of both differences per byte.</summary>
    /// <param name="row">The complete sample pairs, overwritten in place.</param>
    /// <param name="cancellationToken">Cancels between sample batches.</param>
    /// <returns>The number of bytes reconstructed.</returns>
    private static int DecodeVectors(Span<byte> row, CancellationToken cancellationToken)
    {
        ref var start = ref MemoryMarshal.GetReference(row);
        var mask = Vector128.Create(Nibble);
        var carry = Vector128<byte>.Zero;
        var width = Vector128<byte>.Count;
        var index = 0;
        for (; index <= row.Length - width; index += width)
        {
            CheckCancellation(index, cancellationToken);
            var bytes = Vector128.LoadUnsafe(ref start, (nuint)index);
            var low = bytes & mask;
            var prefix = Vector128.ShiftRightLogical(bytes, NibbleBits) + low;
            prefix += Vector128.Shuffle(prefix, Previous);
            prefix += Vector128.Shuffle(prefix, ShiftTwo);
            prefix += Vector128.Shuffle(prefix, ShiftFour);
            prefix += Vector128.Shuffle(prefix, ShiftEight);
            prefix += carry;
            carry = Vector128.Create(prefix.GetElement(width - 1));
            var high = Vector128.ShiftLeft((prefix - low) & mask, NibbleBits);
            (high | (prefix & mask)).StoreUnsafe(ref start, (nuint)index);
        }

        return index;
    }

    /// <summary>Checks cancellation at byte chunk boundaries.</summary>
    /// <param name="offset">The current byte in the row.</param>
    /// <param name="cancellationToken">Cancels sample transformation.</param>
    private static void CheckCancellation(int offset, CancellationToken cancellationToken)
    {
        if ((offset & (PdfPredictorLayout.RecoveryChunkBytes - 1)) == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
