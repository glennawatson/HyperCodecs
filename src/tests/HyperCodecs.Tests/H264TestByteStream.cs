// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Rewrites H.264 from MP4's length-prefixed form into a byte stream with start codes, as MPEG transport streams carry it.</summary>
internal static class H264TestByteStream
{
    /// <summary>The offset of the length size in an AVC decoder configuration record.</summary>
    private const int LengthSizeAt = 4;

    /// <summary>The offset of the sequence parameter set count in the record.</summary>
    private const int SequenceParameterSetCountAt = 5;

    /// <summary>The mask of the sequence parameter set count.</summary>
    private const int SequenceParameterSetCountMask = 0x1F;

    /// <summary>The mask of the length size minus one.</summary>
    private const int LengthSizeMask = 3;

    /// <summary>The bytes before each parameter set in the record.</summary>
    private const int SetLengthBytes = 2;

    /// <summary>Gets the four-byte start code.</summary>
    private static ReadOnlySpan<byte> StartCode => [0, 0, 0, 1];

    /// <summary>Gets the length size of a record.</summary>
    /// <param name="record">The AVC decoder configuration record.</param>
    /// <returns>The bytes of each NAL length.</returns>
    internal static int LengthSizeOf(ReadOnlySpan<byte> record) => (record[LengthSizeAt] & LengthSizeMask) + 1;

    /// <summary>Writes a record's parameter sets as a byte stream.</summary>
    /// <param name="record">The AVC decoder configuration record.</param>
    /// <returns>The sets, each after a start code.</returns>
    internal static byte[] Configuration(ReadOnlySpan<byte> record)
    {
        var output = new List<byte>();
        var position = SequenceParameterSetCountAt + 1;
        CopySets(record, record[SequenceParameterSetCountAt] & SequenceParameterSetCountMask, ref position, output);

        // The picture set count follows the sequence sets; anything after the picture sets is profile data.
        var pictureSets = record[position];
        position++;
        CopySets(record, pictureSets, ref position, output);
        return [.. output];
    }

    /// <summary>Rewrites a length-prefixed packet with start codes.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="lengthSize">The bytes of each NAL length.</param>
    /// <returns>The packet as a byte stream.</returns>
    internal static byte[] Packet(ReadOnlySpan<byte> packet, int lengthSize)
    {
        var output = new List<byte>();
        var position = 0;
        while (position < packet.Length)
        {
            var length = 0;
            for (var index = 0; index < lengthSize; index++)
            {
                length = (length << 8) | packet[position + index];
            }

            output.AddRange(StartCode);
            output.AddRange(packet.Slice(position + lengthSize, length));
            position += lengthSize + length;
        }

        return [.. output];
    }

    /// <summary>Copies length-prefixed parameter sets from a record, each after a start code.</summary>
    /// <param name="record">The record.</param>
    /// <param name="count">The sets to copy.</param>
    /// <param name="position">The offset of the first set's length, which moves past the sets.</param>
    /// <param name="output">Receives the sets.</param>
    private static void CopySets(ReadOnlySpan<byte> record, int count, ref int position, List<byte> output)
    {
        for (var set = 0; set < count; set++)
        {
            var length = BinaryPrimitives.ReadUInt16BigEndian(record[position..]);
            output.AddRange(StartCode);
            output.AddRange(record.Slice(position + SetLengthBytes, length));
            position += SetLengthBytes + length;
        }
    }
}
