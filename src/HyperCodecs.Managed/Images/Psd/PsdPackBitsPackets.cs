// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Psd;

/// <summary>Forms PackBits packets for the independent rows in Adobe's Image Data Section.</summary>
internal static class PsdPackBitsPackets
{
    /// <summary>The maximum number of samples per literal or repeat packet.</summary>
    private const int PacketLimit = 128;

    /// <summary>The shortest repeated sequence worth separating from surrounding literals.</summary>
    private const int RepeatThreshold = 3;

    /// <summary>The distance from the first byte to the third byte of a candidate repeat.</summary>
    private const int ThirdByte = RepeatThreshold - 1;

    /// <summary>The control byte and single sample of a repeat packet.</summary>
    private const int RepeatBytes = 2;

    /// <summary>Returns the maximum packed size for a row, including literal control bytes.</summary>
    /// <param name="length">The positive row byte count.</param>
    /// <returns>The largest encoded row size.</returns>
    internal static int MaximumEncodedLength(int length) => length + ((length - 1) / PacketLimit) + 1;

    /// <summary>Measures or writes the same packets for one complete row.</summary>
    /// <param name="source">The uncompressed bytes of one planar row.</param>
    /// <param name="destination">Space for the largest possible row, or empty to only measure.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <returns>The row's compressed length.</returns>
    internal static int Encode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var written = 0;
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var repeat = CountRepeat(source);
            if (repeat >= RepeatThreshold)
            {
                if (!destination.IsEmpty)
                {
                    destination[written] = unchecked((byte)(1 - repeat));
                    destination[written + 1] = source[0];
                }

                written += RepeatBytes;
                source = source[repeat..];
                continue;
            }

            var literal = CountLiteral(source);
            if (!destination.IsEmpty)
            {
                destination[written] = (byte)(literal - 1);
                source[..literal].CopyTo(destination[(written + 1)..]);
            }

            written += literal + 1;
            source = source[literal..];
        }

        return written;
    }

    /// <summary>Counts equal bytes at the start of a row segment, up to one packet.</summary>
    /// <param name="source">The nonempty input at a packet boundary.</param>
    /// <returns>The prefix repeat length, including the first byte.</returns>
    private static int CountRepeat(ReadOnlySpan<byte> source)
    {
        var candidate = source[..Math.Min(source.Length, PacketLimit)];
        var different = candidate.IndexOfAnyExcept(source[0]);
        return different < 0 ? candidate.Length : different;
    }

    /// <summary>Counts literal bytes up to a repeat or the packet limit.</summary>
    /// <param name="source">The row suffix beginning with a literal sample.</param>
    /// <returns>The number of literal bytes in the next packet.</returns>
    private static int CountLiteral(ReadOnlySpan<byte> source)
    {
        var limit = Math.Min(source.Length, PacketLimit);
        var candidateCount = Math.Min(source.Length - ThirdByte, limit);
        var index = Vector128.IsHardwareAccelerated ? FindVectorRepeat(source, candidateCount) : 1;
        for (; index < candidateCount; index++)
        {
            if (source[index] == source[index + 1] && source[index] == source[index + ThirdByte])
            {
                return index;
            }
        }

        return limit;
    }

    /// <summary>Searches whole vectors for the first repeated triple, starting after the first byte.</summary>
    /// <param name="source">The row suffix beginning with a literal.</param>
    /// <param name="candidateCount">The exclusive byte index of the last possible repeat start.</param>
    /// <returns>The first repeated triple's starting index, or the first index left to check.</returns>
    private static int FindVectorRepeat(ReadOnlySpan<byte> source, int candidateCount)
    {
        ref var first = ref MemoryMarshal.GetReference(source);
        var index = 1;
        for (; index <= candidateCount - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var initial = Vector128.LoadUnsafe(ref first, (nuint)index);
            var next = Vector128.LoadUnsafe(ref first, (nuint)(index + 1));
            var last = Vector128.LoadUnsafe(ref first, (nuint)(index + ThirdByte));
            var matches = Vector128.Equals(initial, next) & Vector128.Equals(initial, last);
            var mask = matches.ExtractMostSignificantBits();
            if (mask != 0)
            {
                return index + BitOperations.TrailingZeroCount(mask);
            }
        }

        return index;
    }
}
