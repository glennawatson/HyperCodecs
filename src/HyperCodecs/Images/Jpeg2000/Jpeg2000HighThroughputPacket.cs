// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Parses placeholder passes and high throughput set lengths as specified in T.814 Annex B.</summary>
internal static class Jpeg2000HighThroughputPacket
{
    /// <summary>Tracks whether the block is still reading placeholders or is inside a real high throughput set.</summary>
    internal enum Cleanup
    {
        /// <summary>No positive cleanup segment has been encountered.</summary>
        Waiting = 0,

        /// <summary>The current high throughput set begins with a positive cleanup segment.</summary>
        Present = 1,

        /// <summary>The current high throughput set is empty and cannot contain refinement bytes.</summary>
        Empty = 2,

        /// <summary>The mixed tile-component uses Part 1 for this block.</summary>
        Legacy = 3,
    }

    /// <summary>Checks whether a pass index starts an high throughput cleanup segment.</summary>
    /// <param name="pass">The zero-based pass, including placeholders.</param>
    /// <returns>Whether the ordinal belongs to cleanup.</returns>
    internal static bool IsCleanup(int pass) => (uint)pass % Jpeg2000HighThroughputCoding.PassesPerSet == 0;

    /// <summary>Reads the segment length that covers any leading placeholders and the first cleanup candidate.</summary>
    /// <param name="bits">The current packet header.</param>
    /// <param name="previous">The number of passes in preceding packets, all still placeholders.</param>
    /// <param name="total">The cumulative number of passes including the current packet.</param>
    /// <param name="lengthBits">The block's current Lblock state.</param>
    /// <returns>The first cleanup, or an empty segment for a packet containing only placeholders.</returns>
    /// <exception cref="InvalidDataException">A placeholder-only field is not zero.</exception>
    internal static Jpeg2000HighThroughputPacketFirstSegment ReadFirst(scoped ref Jpeg2000PacketHeaderBits bits, int previous, int total, int lengthBits)
    {
        // B.3 permits at most two passes after the first real cleanup in this packet.
        var last = total - 1;
        var cleanup = last - (last % Jpeg2000HighThroughputCoding.PassesPerSet);
        var passes = total - previous;
        if (cleanup < previous)
        {
            if (Jpeg2000Packet.ReadSegmentLength(ref bits, passes, lengthBits) != 0)
            {
                throw new InvalidDataException("A JPEG 2000 HT placeholder contribution contains coded bytes.");
            }

            return default;
        }

        var leading = cleanup - previous + 1;
        var length = Jpeg2000Packet.ReadSegmentLength(ref bits, leading, lengthBits);
        if (length == 0)
        {
            // The zero field then describes all passes in the contribution, not just those up to the candidate.
            var extra = BitOperations.Log2((uint)passes) - BitOperations.Log2((uint)leading);
            if (extra != 0 && bits.ReadBits(extra) != 0)
            {
                throw new InvalidDataException("A JPEG 2000 HT placeholder contribution contains coded bytes.");
            }
        }

        return new(cleanup, length);
    }

    /// <summary>Validates the segment lengths that can occur after the first high throughput set starts.</summary>
    /// <param name="current">Whether the current set's cleanup is empty.</param>
    /// <param name="pass">The first pass of this packet contribution.</param>
    /// <param name="length">The number of included bytes.</param>
    /// <returns>The updated state of the latest high throughput set.</returns>
    /// <exception cref="InvalidDataException">The cleanup or refinement length violates T.814 7.1.1 or B.3.</exception>
    internal static Cleanup CheckSegment(Cleanup current, int pass, int length)
    {
        const int RefinementLimit = 2047;
        if (IsCleanup(pass))
        {
            return length switch
            {
                0 => Cleanup.Empty,
                1 or >= ushort.MaxValue => throw new InvalidDataException("Invalid JPEG 2000 HT cleanup segment length."),
                _ => Cleanup.Present,
            };
        }

        if (length >= RefinementLimit || (length != 0 && current != Cleanup.Present))
        {
            throw new InvalidDataException("JPEG 2000 HT refinement has an invalid length or follows an empty cleanup.");
        }

        return current;
    }
}
