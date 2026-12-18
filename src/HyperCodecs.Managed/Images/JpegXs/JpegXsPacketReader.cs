// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.JpegXs;

/// <summary>The independently delimited bitstreams of a JPEG XS packet.</summary>
internal ref struct JpegXsPacketReader
{
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The significance bits.</summary>
    private MostSignificantBitReader _significance;

    /// <summary>The raw or coded bit-plane counts.</summary>
    private MostSignificantBitReader _counts;

    /// <summary>The coefficient bit planes and inline signs.</summary>
    private MostSignificantBitReader _data;

    /// <summary>The separately coded signs.</summary>
    private MostSignificantBitReader _signs;

    /// <summary>Initializes a new instance of the <see cref="JpegXsPacketReader"/> struct.</summary>
    /// <param name="significance">The significance flag bytes.</param>
    /// <param name="counts">The bit-plane count bytes.</param>
    /// <param name="data">The coefficient data bytes.</param>
    /// <param name="signs">The separate sign bytes.</param>
    internal JpegXsPacketReader(ReadOnlySpan<byte> significance, ReadOnlySpan<byte> counts, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signs)
    {
        _significance = new(significance);
        _counts = new(counts);
        _data = new(data);
        _signs = new(signs);
    }

    /// <summary>Reads one group of coefficient bits or inline signs.</summary>
    /// <returns>The packed bits.</returns>
    internal int ReadDataGroup() => (int)_data.Read(JpegXsPackets.GroupSize);

    /// <summary>Reads one raw coefficient bit-plane count.</summary>
    /// <returns>The bit-plane count.</returns>
    internal int ReadRawCount() => (int)_counts.Read(JpegXsPackets.GroupSize);

    /// <summary>Reads the next encoded count bit.</summary>
    /// <returns>The count bit.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ReadCountBit() => _counts.ReadBit();

    /// <summary>Reads the next significance flag.</summary>
    /// <returns>Whether the groups are insignificant.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ReadSignificanceBit() => _significance.ReadBit();

    /// <summary>Reads the next separate coefficient sign.</summary>
    /// <returns>Whether the coefficient is negative.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ReadSignBit() => _signs.ReadBit();

    /// <summary>Checks that each subpacket ends within its declared byte range.</summary>
    internal readonly void CheckPadding()
    {
        CheckPadding(_significance.BitsLeft);
        CheckPadding(_counts.BitsLeft);
        CheckPadding(_data.BitsLeft);
        CheckPadding(_signs.BitsLeft);
    }

    /// <summary>Checks that only alignment bits remain in a subpacket.</summary>
    /// <param name="bitsLeft">The number of bits remaining.</param>
    /// <exception cref="InvalidDataException">The declared packet length does not match its decoded contents.</exception>
    private static void CheckPadding(long bitsLeft)
    {
        if (bitsLeft is < 0 or >= ByteBits)
        {
            throw new InvalidDataException("Invalid JPEG XS subpacket length.");
        }
    }
}
