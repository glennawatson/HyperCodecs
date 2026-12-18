// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tga;

/// <summary>Packetizes one true-colour scanline using the TGA 2.0 run-length format.</summary>
internal static class TgaRunLengthWriter
{
    /// <summary>The high repetition count bit marking a run-length packet.</summary>
    private const int RepeatFlag = 0x80;

    /// <summary>The maximum pixel count represented by the seven count bits.</summary>
    private const int MaximumPacketLength = RepeatFlag;

    /// <summary>Writes raw or run-length packets confined to the supplied scanline.</summary>
    /// <param name="row">The packed straight-alpha RGBA input scanline.</param>
    /// <param name="destination">The receiver of the encoded packets.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <returns>The number of packet bytes written.</returns>
    internal static int WriteRow(ReadOnlySpan<byte> row, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(row);
        var written = 0;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var repeating = pixels.Length > 1 && pixels[0] == pixels[1];
            var count = repeating ? CountRun(pixels) : CountRaw(pixels);
            var payload = MemoryMarshal.AsBytes(pixels[..(repeating ? 1 : count)]);
            written += WritePacket(destination, payload, (repeating ? RepeatFlag : 0) | (count - 1));
            pixels = pixels[count..];
        }

        return written;
    }

    /// <summary>Writes the count byte and its stored BGRA pixels.</summary>
    /// <param name="destination">The receiver of the packet.</param>
    /// <param name="payload">One RGBA pixel for a run, or the literal pixels for a raw packet.</param>
    /// <param name="header">The repetition flag and pixel count minus one.</param>
    /// <returns>The number of packet bytes written.</returns>
    private static int WritePacket(IBufferWriter<byte> destination, ReadOnlySpan<byte> payload, int header)
    {
        // RUN-LENGTH ENCODING OF IMAGES: Run-Length Packet and Raw Packet.
        var length = payload.Length + 1;
        var target = destination.GetSpan(length)[..length];
        target[0] = (byte)header;
        TgaBlueGreenRed.SwapRedBlue(payload, target[1..]);
        destination.Advance(length);
        return length;
    }

    /// <summary>Counts identical adjacent samples up to the packet limit.</summary>
    /// <param name="pixels">The remaining pixels starting with two equal samples.</param>
    /// <returns>The count represented by one run-length packet.</returns>
    private static int CountRun(ReadOnlySpan<uint> pixels)
    {
        var limit = Math.Min(pixels.Length, MaximumPacketLength);
        var different = pixels[..limit].IndexOfAnyExcept(pixels[0]);
        return different < 0 ? limit : different;
    }

    /// <summary>Stops a raw packet before the next run or the packet limit.</summary>
    /// <param name="pixels">The remaining pixels without a run starting at the first pixel.</param>
    /// <returns>The count represented by one raw packet.</returns>
    private static int CountRaw(ReadOnlySpan<uint> pixels)
    {
        var limit = Math.Min(pixels.Length, MaximumPacketLength);
        var adjacent = Math.Min(pixels.Length - 1, limit);
        var index = 1;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; index <= adjacent - Vector128<uint>.Count; index += Vector128<uint>.Count)
            {
                var matches = AdjacentMatches(pixels, index);
                if (matches != 0)
                {
                    return index + BitOperations.TrailingZeroCount(matches);
                }
            }
        }

        for (; index < adjacent; index++)
        {
            if (pixels[index] == pixels[index + 1])
            {
                return index;
            }
        }

        return limit;
    }

    /// <summary>Compares adjacent complete RGBA samples in the vector.</summary>
    /// <param name="pixels">The scanline pixels.</param>
    /// <param name="index">The first adjacency to compare.</param>
    /// <returns>A bit mask of equal neighbours.</returns>
    private static uint AdjacentMatches(ReadOnlySpan<uint> pixels, int index)
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        var left = Vector128.LoadUnsafe(ref first, (nuint)index);
        var right = Vector128.LoadUnsafe(ref first, (nuint)(index + 1));
        return Vector128.Equals(left, right).ExtractMostSignificantBits();
    }
}
