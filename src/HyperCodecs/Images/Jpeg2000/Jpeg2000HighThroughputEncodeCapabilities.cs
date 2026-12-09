// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes the Rsiz flag and CAP marker that declare an HTONLY, SINGLEHT codestream (T.814 A.2 and A.3).</summary>
internal static class Jpeg2000HighThroughputEncodeCapabilities
{
    /// <summary>The Rsiz bit for extended capabilities signalled by CAP.</summary>
    internal const ushort Extended = 0x4000;

    /// <summary>The Pcap bit for Part 15.</summary>
    private const uint Part15 = 0x00020000;

    /// <summary>The Ccap15 bit for high throughput blocks used with the irreversible transform (HTIRV).</summary>
    private const ushort Irreversible = 0x0020;

    /// <summary>The CAP segment length, excluding the marker.</summary>
    private const ushort SegmentLength = sizeof(ushort) + sizeof(uint) + sizeof(ushort);

    /// <summary>The bits of the magnitude bound in the smallest bound class.</summary>
    private const int MinimumBound = 8;

    /// <summary>The largest bound with one bit per step (P below 20).</summary>
    private const int LinearLimit = 27;

    /// <summary>The bound field at which the step grows to four bits.</summary>
    private const int CoarseStart = 19;

    /// <summary>The bound increase per class from P = 20.</summary>
    private const int CoarseStep = 4;

    /// <summary>The largest bound expressible below the final class.</summary>
    private const int CoarseLimit = 71;

    /// <summary>The final bound class.</summary>
    private const int UnboundedClass = 31;

    /// <summary>Writes the CAP marker after SIZ.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="quantization">One or more consecutive QCD/QCC payloads, each <paramref name="tableLength"/> bytes long.</param>
    /// <param name="tableLength">The length of each payload.</param>
    /// <param name="irreversible">Whether the 9/7 transform is used.</param>
    internal static void Write(IBufferWriter<byte> destination, ReadOnlySpan<byte> quantization, int tableLength, bool irreversible)
    {
        const ushort CapabilitiesMarker = 0xFF50;
        var bound = 0;
        for (var offset = 0; offset + tableLength <= quantization.Length; offset += tableLength)
        {
            bound = Math.Max(bound, MagnitudeBits(quantization.Slice(offset, tableLength)));
        }

        var flags = (ushort)(BoundClass(bound) | (irreversible ? Irreversible : 0));
        const int ProfileOffset = sizeof(ushort) + sizeof(ushort);
        const int FlagsOffset = ProfileOffset + sizeof(uint);
        var target = destination.GetSpan(SegmentLength + sizeof(ushort));
        BinaryPrimitives.WriteUInt16BigEndian(target, CapabilitiesMarker);
        BinaryPrimitives.WriteUInt16BigEndian(target[sizeof(ushort)..], SegmentLength);
        BinaryPrimitives.WriteUInt32BigEndian(target[ProfileOffset..], Part15);
        BinaryPrimitives.WriteUInt16BigEndian(target[FlagsOffset..], flags);
        destination.Advance(SegmentLength + sizeof(ushort));
    }

    /// <summary>Finds the largest Mb = G + epsilon - 1 among a quantizer's subbands (T.800 E-2).</summary>
    /// <param name="table">The QCD payload: Sqcd then one or two bytes per subband.</param>
    /// <returns>The largest magnitude bit count.</returns>
    internal static int MagnitudeBits(ReadOnlySpan<byte> table)
    {
        const int GuardShift = 5;
        const int StyleMask = 0x1F;
        const int ReversibleShift = 3;
        const int ScalarShift = 11;
        var guard = table[0] >> GuardShift;
        var entries = table[1..];
        var exponent = 0;
        if ((table[0] & StyleMask) == 0)
        {
            foreach (var entry in entries)
            {
                exponent = Math.Max(exponent, entry >> ReversibleShift);
            }
        }
        else
        {
            for (var offset = 0; offset + sizeof(ushort) <= entries.Length; offset += sizeof(ushort))
            {
                exponent = Math.Max(exponent, BinaryPrimitives.ReadUInt16BigEndian(entries[offset..]) >> ScalarShift);
            }
        }

        return guard + exponent - 1;
    }

    /// <summary>Selects the smallest MAGBP class P whose bound B covers the magnitudes (T.814 A.3.7).</summary>
    /// <param name="bits">The largest magnitude bit count.</param>
    /// <returns>The five-bit P field.</returns>
    internal static int BoundClass(int bits) => bits switch
    {
        <= MinimumBound => 0,
        <= LinearLimit => bits - MinimumBound,
        <= CoarseLimit => CoarseStart + ((bits - LinearLimit + CoarseStep - 1) / CoarseStep),
        _ => UnboundedClass,
    };
}
