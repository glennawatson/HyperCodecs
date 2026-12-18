// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Vp6;

/// <summary>Decodes the binary arithmetic code ("BoolCoder") of VP6 section 7.3 from one partition.</summary>
/// <remarks>
/// Bytes past the end of the partition read as zero, because an encoder may stop writing while the decoder still looks ahead.
/// The decoder keeps 16 bits of look-ahead below the 8-bit interval, the way the On2 and FFmpeg decoders do.
/// </remarks>
internal ref struct Vp6RangeDecoder
{
    /// <summary>The entries of each tree node: a jump or negated leaf value, then a probability index.</summary>
    private const int TreeEntryLength = 2;

    /// <summary>The widest interval.</summary>
    private const int FullRange = 255;

    /// <summary>The bits of look-ahead held below the interval.</summary>
    private const int LookAheadBits = 16;

    /// <summary>The bytes read when the decoder starts.</summary>
    private const int StartBytes = 3;

    /// <summary>The leading zero count of a normalized 32-bit interval.</summary>
    private const int NormalizedLeadingZeros = 24;

    /// <summary>The probability scale in bits.</summary>
    private const int ProbabilityBits = 8;

    /// <summary>How many macroblocks may start after the partition is spent before the data is treated as truncated.</summary>
    private const int SpentMacroblockLimit = 10;

    /// <summary>The partition.</summary>
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>The next unread byte.</summary>
    private int _position;

    /// <summary>The width of the current interval, from 1 to 255 after normalization.</summary>
    private int _range;

    /// <summary>The code value with <see cref="LookAheadBits"/> look-ahead bits below the interval.</summary>
    private uint _value;

    /// <summary>The negated count of look-ahead bits still buffered; zero or more means the buffer must be refilled.</summary>
    private int _bits;

    /// <summary>How many times a macroblock started after the partition was spent.</summary>
    private int _spentChecks;

    /// <summary>Initializes a new instance of the <see cref="Vp6RangeDecoder"/> struct.</summary>
    /// <param name="data">The partition; bytes past its end read as zero.</param>
    internal Vp6RangeDecoder(ReadOnlySpan<byte> data)
    {
        _data = data;
        _range = FullRange;
        _bits = -LookAheadBits;
        for (var index = 0; index < StartBytes; index++)
        {
            _value = (_value << ProbabilityBits) | ByteAt(index);
        }

        _position = StartBytes;
    }

    /// <summary>Checks, at the start of a macroblock, whether decoding has run far past the end of the partition.</summary>
    /// <returns>Whether more than ten macroblocks have started with nothing left to read.</returns>
    internal bool IsTruncated()
    {
        if (_position >= _data.Length && _bits >= 0)
        {
            _spentChecks++;
        }

        return _spentChecks > SpentMacroblockLimit;
    }

    /// <summary>Reads one decision with a probability of zero out of 256.</summary>
    /// <param name="probability">The probability that the decision is zero, from 0 to 255.</param>
    /// <returns>Whether the decision is one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Read(int probability)
    {
        var value = Normalize();
        var split = 1 + (((_range - 1) * probability) >> ProbabilityBits);
        var threshold = (uint)split << LookAheadBits;
        if (value >= threshold)
        {
            _range -= split;
            _value = value - threshold;
            return true;
        }

        _range = split;
        _value = value;
        return false;
    }

    /// <summary>Reads one decision with even odds.</summary>
    /// <returns>Whether the decision is one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ReadEven()
    {
        var value = Normalize();
        var split = (_range + 1) >> 1;
        var threshold = (uint)split << LookAheadBits;
        if (value >= threshold)
        {
            _range -= split;
            _value = value - threshold;
            return true;
        }

        _range = split;
        _value = value;
        return false;
    }

    /// <summary>Reads an unsigned value of even-odds decisions, most significant first.</summary>
    /// <param name="count">The number of decisions.</param>
    /// <returns>The value.</returns>
    internal int ReadLiteral(int count)
    {
        var value = 0;
        for (var index = 0; index < count; index++)
        {
            value = (value << 1) | (ReadEven() ? 1 : 0);
        }

        return value;
    }

    /// <summary>Reads a 7-bit probability update and scales it to 8 bits, never returning zero.</summary>
    /// <returns>The probability, from 1 to 254.</returns>
    internal int ReadProbability()
    {
        const int UpdateBits = 7;
        var value = ReadLiteral(UpdateBits) << 1;
        return value == 0 ? 1 : value;
    }

    /// <summary>Reads a value by walking a decision tree.</summary>
    /// <param name="tree">Pairs of entries: a positive jump to the one branch and the index of its probability, or a leaf holding the negated value.</param>
    /// <param name="probabilities">The probabilities the tree indexes.</param>
    /// <returns>The value at the leaf.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ReadTree(scoped ReadOnlySpan<sbyte> tree, scoped ReadOnlySpan<byte> probabilities)
    {
        var node = 0;
        while (tree[node] > 0)
        {
            node += Read(probabilities[tree[node + 1]]) ? tree[node] * TreeEntryLength : TreeEntryLength;
        }

        return -tree[node];
    }

    /// <summary>Doubles the interval until it is at least 128, refilling the look-ahead when it runs out.</summary>
    /// <returns>The normalized code value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint Normalize()
    {
        var shift = BitOperations.LeadingZeroCount((uint)_range) - NormalizedLeadingZeros;
        _range <<= shift;
        var value = _value << shift;
        _bits += shift;
        if (_bits >= 0 && _position < _data.Length)
        {
            value |= ((ByteAt(_position) << ProbabilityBits) | ByteAt(_position + 1)) << _bits;
            _position += sizeof(ushort);
            _bits -= LookAheadBits;
        }

        return value;
    }

    /// <summary>Reads a byte of the partition, or zero past its end.</summary>
    /// <param name="index">The byte offset.</param>
    /// <returns>The byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly uint ByteAt(int index) => (uint)index < (uint)_data.Length ? _data[index] : 0U;
}
