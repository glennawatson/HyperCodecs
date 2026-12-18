// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.Vp9;

/// <summary>Decodes a bounded VP9 section 9.2 boolean partition.</summary>
internal ref struct Vp9BoolReader
{
    /// <summary>The equiprobable branch probability.</summary>
    private const int Half = 128;

    /// <summary>The width in bits of the normalized interval.</summary>
    private const int ByteBits = 8;

    /// <summary>The excess high bits in the 32-bit leading-zero count.</summary>
    private const int UpperBits = 24;

    /// <summary>The largest padding field consumed by the underlying bit reader.</summary>
    private const int PaddingReadBits = 32;

    /// <summary>Bits used to extend the current interval.</summary>
    private MostSignificantBitReader _bits;

    /// <summary>The undecoded value relative to the current interval.</summary>
    private uint _value;

    /// <summary>The normalized width of the current coding interval.</summary>
    private uint _range;

    /// <summary>Initializes a new instance of the <see cref="Vp9BoolReader"/> struct.</summary>
    /// <param name="data">The complete bounded partition.</param>
    /// <exception cref="InvalidDataException">The zero marker is missing.</exception>
    internal Vp9BoolReader(ReadOnlySpan<byte> data)
    {
        _bits = new(data);
        _value = _bits.Read(ByteBits);
        _range = byte.MaxValue;
        if (Read(Half) || _bits.IsOverrun)
        {
            throw new InvalidDataException("The VP9 boolean partition has no zero marker.");
        }
    }

    /// <summary>Reads a boolean using the given probability of zero.</summary>
    /// <param name="probability">The probability scaled to 256.</param>
    /// <returns>Whether the decoded bit is one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Read(int probability)
    {
        var split = 1 + (((_range - 1) * (uint)probability) >> ByteBits);
        var high = _value >= split;
        var range = high ? _range - split : split;
        var value = high ? _value - split : _value;
        var shift = BitOperations.LeadingZeroCount(range) - UpperBits;
        _range = range << shift;
        _value = (value << shift) | _bits.Read(shift);
        return high;
    }

    /// <summary>Reads one equiprobable bit.</summary>
    /// <returns>Whether the bit is one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ReadBit() => Read(Half);

    /// <summary>Reads an unsigned equiprobable literal.</summary>
    /// <param name="width">The literal width in bits.</param>
    /// <returns>The literal.</returns>
    internal int Literal(int width)
    {
        var value = 0;
        for (var bit = 0; bit < width; bit++)
        {
            value = (value << 1) | (ReadBit() ? 1 : 0);
        }

        return value;
    }

    /// <summary>Reads a symbol from a fixed VP9 branch tree.</summary>
    /// <param name="tree">Positive child indices and nonpositive leaves.</param>
    /// <param name="probabilities">Probabilities indexed by the branch pair.</param>
    /// <returns>The decoded leaf value.</returns>
    internal int ReadTree(scoped ReadOnlySpan<sbyte> tree, scoped ReadOnlySpan<byte> probabilities)
    {
        var node = 0;
        do
        {
            node = tree[node + (Read(probabilities[node >> 1]) ? 1 : 0)];
        }
        while (node > 0);

        return -node;
    }

    /// <summary>Checks the partition was not overread and any unused bytes are zero.</summary>
    /// <param name="partition">The name of the coded partition for error reports.</param>
    /// <exception cref="InvalidDataException">The partition is truncated or has nonzero padding.</exception>
    internal void Finish(string partition)
    {
        CheckBounds();

        while (_bits.BitsLeft != 0)
        {
            if (_bits.Read((int)Math.Min(PaddingReadBits, _bits.BitsLeft)) != 0)
            {
                throw new InvalidDataException($"The VP9 {partition} contains nonzero padding.");
            }
        }
    }

    /// <summary>Stops decoding when the most recent superblock consumed missing data.</summary>
    /// <exception cref="InvalidDataException">The partition is truncated.</exception>
    internal readonly void CheckBounds()
    {
        if (_bits.IsOverrun)
        {
            throw new InvalidDataException("The VP9 boolean partition ends inside a symbol.");
        }
    }
}
