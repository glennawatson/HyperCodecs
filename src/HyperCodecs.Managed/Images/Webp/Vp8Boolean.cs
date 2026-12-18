// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Images.Webp;

/// <summary>Decodes arithmetic-coded booleans within one bounded VP8 partition.</summary>
internal ref struct Vp8Boolean
{
    /// <summary>The base-two exponent of the probability scale.</summary>
    private const int ProbabilityBits = 8;

    /// <summary>The probability of zero for a raw bit.</summary>
    private const int Half = 128;

    /// <summary>The largest range in a normalized boolean interval.</summary>
    private const int FullRange = 255;

    /// <summary>The leading zero count of a normalized interval.</summary>
    private const int NormalizedLeadingZeros = 24;

    /// <summary>The partition bytes that have not been consumed.</summary>
    private ReadOnlySpan<byte> _remaining;

    /// <summary>The arithmetic code value relative to the current interval.</summary>
    private uint _value;

    /// <summary>The width of the current interval.</summary>
    private int _range = FullRange;

    /// <summary>The number of consumed bits since the last input byte.</summary>
    private int _shifted;

    /// <summary>Initializes a new instance of the <see cref="Vp8Boolean"/> struct.</summary>
    /// <param name="partition">The bounded arithmetic stream.</param>
    /// <exception cref="InvalidDataException">The partition cannot contain the initial arithmetic code.</exception>
    internal Vp8Boolean(ReadOnlySpan<byte> partition)
    {
        if (partition.Length < sizeof(ushort))
        {
            throw new InvalidDataException("Truncated VP8 partition.");
        }

        _value = BinaryPrimitives.ReadUInt16BigEndian(partition);
        _remaining = partition[sizeof(ushort)..];
    }

    /// <summary>Opens a video coefficient partition that may have no coefficient symbols.</summary>
    /// <param name="partition">The bounded VP8 coefficient stream.</param>
    /// <returns>The video token reader without requiring two bytes of lookahead when no tokens are coded.</returns>
    internal static Vp8Boolean OpenVideoTokens(ReadOnlySpan<byte> partition)
    {
        if (partition.Length >= sizeof(ushort))
        {
            return new(partition);
        }

        // The unused low byte of a short arithmetic code is zero. An empty partition cannot supply a token at all.
        return partition.IsEmpty
            ? new() { _range = FullRange, _shifted = ProbabilityBits }
            : new() { _range = FullRange, _value = (uint)partition[0] << ProbabilityBits };
    }

    /// <summary>Reads one bit at a given probability of zero.</summary>
    /// <param name="probability">The probability scaled to 256.</param>
    /// <returns>The decoded bit.</returns>
    internal int Read(int probability)
    {
        var split = 1 + (((_range - 1) * probability) >> ProbabilityBits);
        var threshold = (uint)split << ProbabilityBits;
        var one = _value >= threshold;
        if (one)
        {
            _value -= threshold;
        }

        var range = one ? _range - split : split;
        var shift = BitOperations.LeadingZeroCount((uint)range) - NormalizedLeadingZeros;
        _range = range << shift;
        _value <<= shift;
        _shifted += shift;
        if (_shifted >= ProbabilityBits)
        {
            Refill();
        }

        return one ? 1 : 0;
    }

    /// <summary>Reads an equiprobable bit flag.</summary>
    /// <returns>Whether the bit is set.</returns>
    internal bool Flag() => Read(Half) != 0;

    /// <summary>Reads an unsigned field most significant bit first.</summary>
    /// <param name="count">The number of bits to decode.</param>
    /// <returns>The decoded field.</returns>
    internal int Literal(int count)
    {
        var value = 0;
        for (var index = 0; index < count; index++)
        {
            value = (value << 1) | Read(Half);
        }

        return value;
    }

    /// <summary>Reads an optional magnitude followed by its sign.</summary>
    /// <param name="count">The number of magnitude bits.</param>
    /// <returns>The decoded signed value or zero for an absent value.</returns>
    internal int OptionalSigned(int count)
    {
        if (!Flag())
        {
            return 0;
        }

        var magnitude = Literal(count);
        return Flag() ? -magnitude : magnitude;
    }

    /// <summary>Reads a symbol using offsets into a binary tree and one probability per branch.</summary>
    /// <param name="tree">The tree, with nonpositive entries denoting leaves.</param>
    /// <param name="probabilities">The probabilities for the even branch indices.</param>
    /// <param name="root">The initial branch index.</param>
    /// <returns>The decoded symbol.</returns>
    internal int Symbol(scoped ReadOnlySpan<sbyte> tree, scoped ReadOnlySpan<byte> probabilities, int root)
    {
        var node = root;
        do
        {
            node = tree[node + Read(probabilities[node >> 1])];
        }
        while (node > 0);

        return -node;
    }

    /// <summary>Loads an additional byte while renormalizing.</summary>
    /// <exception cref="InvalidDataException">The partition ends before the next byte.</exception>
    private void Refill()
    {
        if (_remaining.IsEmpty)
        {
            throw new InvalidDataException("Truncated VP8 boolean stream.");
        }

        _shifted -= ProbabilityBits;
        _value |= (uint)_remaining[0] << _shifted;
        _remaining = _remaining[1..];
    }
}
