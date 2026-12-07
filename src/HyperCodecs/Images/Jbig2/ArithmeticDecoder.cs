// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Reads the binary MQ arithmetic code defined by T.88 Annex E.</summary>
internal ref struct ArithmeticDecoder
{
    /// <summary>The low-order arithmetic register width.</summary>
    private const int RegisterBits = 16;

    /// <summary>The number of bits supplied by an ordinary source byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits supplied by a source byte following FF.</summary>
    private const int StuffedBits = 7;

    /// <summary>The largest stuffed byte after FF.</summary>
    private const byte StuffedLimit = 0x8F;

    /// <summary>The second byte of the terminating marker.</summary>
    private const byte EndMarker = 0xAC;

    /// <summary>The virtual byte supplied without bit stuffing after termination.</summary>
    private const uint VirtualByte = 0xFF00;

    /// <summary>The bounded entropy data up to and including the terminating marker prefix.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The current input byte position.</summary>
    private int _offset;

    /// <summary>The remaining interval length.</summary>
    private uint _interval;

    /// <summary>The encoded point within the interval.</summary>
    private uint _code;

    /// <summary>The number of low-order input bits available for shifting.</summary>
    private int _bits;

    /// <summary>Initializes a new instance of the <see cref="ArithmeticDecoder"/> struct.</summary>
    /// <param name="source">The encoded data bounded by its segment or substream length.</param>
    /// <exception cref="InvalidDataException">The arithmetic data lacks its termination marker prefix.</exception>
    internal ArithmeticDecoder(ReadOnlySpan<byte> source)
    {
        ReadOnlySpan<byte> marker = [byte.MaxValue, EndMarker];
        if (source.EndsWith(marker))
        {
            source = source[..^1];
        }

        if (source.IsEmpty || source[^1] != byte.MaxValue)
        {
            throw new InvalidDataException("The JBIG2 arithmetic data has no terminating marker.");
        }

        _source = source;
        _interval = ArithmeticProbability.NormalInterval;
        _code = (uint)source[0] << RegisterBits;
        ReadByte();
        _code <<= StuffedBits;
        _bits -= StuffedBits;
    }

    /// <summary>Reads one binary decision and updates its probability state.</summary>
    /// <param name="context">The state and sense for the decision.</param>
    /// <returns>The decoded bit.</returns>
    internal int ReadBit(scoped ref byte context)
    {
        var state = context & ArithmeticProbability.StateMask;
        var sense = context & ArithmeticProbability.SenseBit;
        var probability = ArithmeticProbability.Intervals[state];
        _interval -= probability;
        var smallerCode = (_code >> RegisterBits) < probability;
        if (!smallerCode)
        {
            _code -= (uint)probability << RegisterBits;
            if (_interval >= ArithmeticProbability.NormalInterval)
            {
                return sense >> StuffedBits;
            }
        }

        var exchange = _interval < probability;
        if (smallerCode)
        {
            _interval = probability;
        }

        var lessLikely = smallerCode != exchange;
        var next = lessLikely ? ArithmeticProbability.LessLikelyStates[state] : ArithmeticProbability.MoreLikelyStates[state];
        context = (byte)(next ^ sense);
        Renormalize();
        return (sense >> StuffedBits) ^ (lessLikely ? 1 : 0);
    }

    /// <summary>Shifts new bits into the code register until the interval is normal.</summary>
    private void Renormalize()
    {
        do
        {
            if (_bits == 0)
            {
                ReadByte();
            }

            _interval <<= 1;
            _code <<= 1;
            _bits--;
        }
        while (_interval < ArithmeticProbability.NormalInterval);
    }

    /// <summary>Supplies ordinary, stuffed, or virtual termination bits.</summary>
    /// <exception cref="InvalidDataException">The entropy stream has an unexpected interior marker.</exception>
    private void ReadByte()
    {
        _bits = ByteBits;
        if (_source[_offset] != byte.MaxValue)
        {
            _offset++;
            _code += (uint)_source[_offset] << ByteBits;
            return;
        }

        // Bounded ITU test streams can stop at the FF prefix. Annex E supplies the same one-bits in either case.
        if (_offset == _source.Length - 1)
        {
            _code += VirtualByte;
            return;
        }

        var next = _source[_offset + 1];
        if (next <= StuffedLimit)
        {
            _offset++;
            _code += (uint)next << (ByteBits + 1);
            _bits = StuffedBits;
            return;
        }

        throw new InvalidDataException("An unexpected marker occurs inside JBIG2 arithmetic data.");
    }
}
