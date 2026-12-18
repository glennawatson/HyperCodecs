// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>Reads the JPEG-LS coded bits, omitting the bit stuffed after each FF data byte.</summary>
internal ref struct JpegLsEntropy
{
    /// <summary>The width of a coded byte with no stuffed bit.</summary>
    private const int ByteBits = 8;

    /// <summary>The unconsumed bytes of the stream, including markers.</summary>
    private ReadOnlySpan<byte> _remaining;

    /// <summary>The low-order bits of the current coded byte.</summary>
    private int _bits;

    /// <summary>The number of bits remaining in the current byte.</summary>
    private int _count;

    /// <summary>Whether the next byte has a stuffed top bit.</summary>
    private bool _stuffed;

    /// <summary>Initializes a new instance of the <see cref="JpegLsEntropy"/> struct.</summary>
    /// <param name="source">The scan bytes and all following markers.</param>
    internal JpegLsEntropy(ReadOnlySpan<byte> source) => _remaining = source;

    /// <summary>Reads a limited length Golomb code.</summary>
    /// <param name="remainderBits">The Golomb remainder width.</param>
    /// <param name="limit">The total code bit limit.</param>
    /// <param name="residualBits">The escape residual width.</param>
    /// <returns>The mapped residual.</returns>
    /// <exception cref="InvalidDataException">The Golomb code uses an invalid length.</exception>
    internal int ReadMappedResidual(int remainderBits, int limit, int residualBits)
    {
        var threshold = limit - residualBits - 1;
        for (var quotient = 0; quotient < threshold; quotient++)
        {
            if (ReadBit() != 0)
            {
                return (quotient << remainderBits) | ReadBits(remainderBits);
            }
        }

        if (ReadBit() == 0)
        {
            throw new InvalidDataException("A JPEG-LS Golomb code exceeds its length limit.");
        }

        return ReadBits(residualBits) + 1;
    }

    /// <summary>Returns the next coded bit.</summary>
    /// <returns>One or zero.</returns>
    internal int ReadBit()
    {
        if (_count == 0)
        {
            Refill();
        }

        _count--;
        return (_bits >> _count) & 1;
    }

    /// <summary>Reads an unsigned fixed-width field in coded bit order.</summary>
    /// <param name="count">The number of coded bits.</param>
    /// <returns>The field value.</returns>
    internal int ReadBits(int count)
    {
        var value = 0;
        while (count > 0)
        {
            if (_count == 0)
            {
                Refill();
            }

            var take = Math.Min(count, _count);
            _count -= take;
            value = (value << take) | ((_bits >> _count) & ((1 << take) - 1));
            count -= take;
        }

        return value;
    }

    /// <summary>Consumes scan padding and returns the stream at the next marker.</summary>
    /// <returns>The unconsumed marker and following bytes.</returns>
    /// <exception cref="InvalidDataException">The coded segment lacks a terminating marker.</exception>
    internal ReadOnlySpan<byte> EndSegment()
    {
        if (_stuffed)
        {
            ValidatePadding();
            Refill();
        }

        ValidatePadding();
        if (!StartsMarker())
        {
            throw new InvalidDataException("A marker must follow the JPEG-LS coded segment.");
        }

        return _remaining;
    }

    /// <summary>Checks the expected marker and enters the next independent row group.</summary>
    /// <param name="expected">The restart marker number, including the restart marker base.</param>
    /// <exception cref="InvalidDataException">The marker is out of sequence.</exception>
    internal void Restart(int expected)
    {
        var remaining = EndSegment();
        var index = remaining.IndexOfAnyExcept(JpegLsMarkers.Prefix);
        if (index < 0 || remaining[index] != expected)
        {
            throw new InvalidDataException("A JPEG-LS restart marker is missing or out of sequence.");
        }

        _remaining = remaining[(index + 1)..];
        _count = 0;
        _stuffed = false;
    }

    /// <summary>Consumes zero padding before a marker.</summary>
    /// <exception cref="InvalidDataException">A scan padding bit is nonzero.</exception>
    private readonly void ValidatePadding()
    {
        if ((_bits & ((1 << _count) - 1)) != 0)
        {
            throw new InvalidDataException("JPEG-LS scan padding contains a nonzero bit.");
        }
    }

    /// <summary>Checks for a marker instead of an FF data byte with a stuffed bit.</summary>
    /// <returns>Whether the next byte pair starts a marker.</returns>
    private readonly bool StartsMarker() =>
        _remaining.Length >= sizeof(ushort) && _remaining[0] == JpegLsMarkers.Prefix && _remaining[1] >= JpegLsMarkers.MarkerBit;

    /// <summary>Loads a coded byte, rejecting any attempt to decode through a marker.</summary>
    /// <exception cref="InvalidDataException">A required coded byte is missing.</exception>
    private void Refill()
    {
        if (_remaining.IsEmpty || StartsMarker())
        {
            throw new InvalidDataException("The JPEG-LS coded scan ended early.");
        }

        _bits = _remaining[0];
        _remaining = _remaining[1..];
        _count = ByteBits - (_stuffed ? 1 : 0);
        _stuffed = _bits == JpegLsMarkers.Prefix;
    }
}
