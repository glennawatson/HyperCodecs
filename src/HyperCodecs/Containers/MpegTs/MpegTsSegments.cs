// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Containers.MpegProgram;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Maps an elementary stream, which transport packets carry in pieces, back to the file.</summary>
internal static class MpegTsSegments
{
    /// <summary>The widest file range read in one go for a packet: 16 MiB, far more than the pieces of a sound frame or a picture span.</summary>
    internal const int LongestRangeRead = 1 << 24;

    /// <summary>Finds the file offset of a byte of an elementary stream.</summary>
    /// <param name="segments">The stream's pieces, in order.</param>
    /// <param name="streamOffset">The byte's offset in the stream.</param>
    /// <returns>The byte's file offset.</returns>
    internal static long FileOffsetOf(ReadOnlySpan<MpegProgramVideoSegment> segments, long streamOffset)
    {
        var segment = segments[IndexOf(segments, streamOffset)];
        return segment.FileOffset + (streamOffset - segment.VideoOffset);
    }

    /// <summary>
    /// Copies bytes of an elementary stream from the file with one read of the file range that holds all their pieces, which is
    /// much quicker than a read for each transport packet. Pieces spread wider than <see cref="LongestRangeRead"/> are read one by one.
    /// </summary>
    /// <param name="source">The file.</param>
    /// <param name="segments">The stream's pieces, in order.</param>
    /// <param name="streamOffset">The offset in the stream of the first byte.</param>
    /// <param name="destination">Receives the bytes.</param>
    /// <param name="scratch">The caller's pooled buffer for the file range, replaced by a larger one when it is too short.</param>
    /// <returns><see langword="false"/> when the stream or the file ends first.</returns>
    internal static bool CopyRange(Stream source, ReadOnlySpan<MpegProgramVideoSegment> segments, long streamOffset, Span<byte> destination, ref byte[] scratch)
    {
        var first = IndexOf(segments, streamOffset);
        var last = first;
        var covered = segments[first].VideoEnd - streamOffset;
        while (covered < destination.Length)
        {
            last++;
            if (last >= segments.Length)
            {
                return false;
            }

            covered += segments[last].Length;
        }

        var start = segments[first].FileOffset + (streamOffset - segments[first].VideoOffset);
        var end = segments[last].FileOffset + segments[last].Length - (covered - destination.Length);
        if (end - start > LongestRangeRead)
        {
            return CopyPieces(source, segments[first..(last + 1)], streamOffset, destination);
        }

        var length = (int)(end - start);
        if (scratch.Length < length)
        {
            ReturnScratch(scratch);
            scratch = ArrayPool<byte>.Shared.Rent(length);
        }

        source.Position = start;
        if (source.ReadAtLeast(scratch.AsSpan(0, length), length, false) != length)
        {
            return false;
        }

        for (var index = first; !destination.IsEmpty; index++)
        {
            var segment = segments[index];
            var skip = streamOffset - segment.VideoOffset;
            var piece = (int)Math.Min(segment.Length - skip, destination.Length);
            scratch.AsSpan((int)(segment.FileOffset + skip - start), piece).CopyTo(destination);
            destination = destination[piece..];
            streamOffset += piece;
        }

        return true;
    }

    /// <summary>Gives a scratch buffer back to the pool; the empty buffer a container starts with was never rented.</summary>
    /// <param name="scratch">The buffer.</param>
    internal static void ReturnScratch(byte[] scratch)
    {
        if (scratch.Length != 0)
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>Copies bytes of an elementary stream from the file one piece at a time.</summary>
    /// <param name="source">The file.</param>
    /// <param name="pieces">The pieces that hold the bytes, from the one holding the first byte.</param>
    /// <param name="streamOffset">The offset in the stream of the first byte.</param>
    /// <param name="destination">Receives the bytes, which the pieces cover.</param>
    /// <returns><see langword="false"/> when the file ends first.</returns>
    private static bool CopyPieces(Stream source, ReadOnlySpan<MpegProgramVideoSegment> pieces, long streamOffset, Span<byte> destination)
    {
        foreach (var segment in pieces)
        {
            var skip = streamOffset - segment.VideoOffset;
            var length = (int)Math.Min(segment.Length - skip, destination.Length);
            source.Position = segment.FileOffset + skip;
            if (source.ReadAtLeast(destination[..length], length, false) != length)
            {
                return false;
            }

            destination = destination[length..];
            streamOffset += length;
        }

        return true;
    }

    /// <summary>Finds the piece that holds a byte of the stream.</summary>
    /// <param name="segments">The stream's pieces, in order.</param>
    /// <param name="streamOffset">The byte's offset in the stream, which must be inside it.</param>
    /// <returns>The index of the last piece that starts at or before the byte.</returns>
    private static int IndexOf(ReadOnlySpan<MpegProgramVideoSegment> segments, long streamOffset)
    {
        var first = 0;
        var end = segments.Length;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (segments[middle].VideoOffset <= streamOffset)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        return first - 1;
    }
}
