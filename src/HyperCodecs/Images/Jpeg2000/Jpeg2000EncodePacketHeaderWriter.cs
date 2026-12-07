// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Packs most-significant-first header bits with the B.10.1 FF stuffing rule.</summary>
internal ref struct Jpeg2000EncodePacketHeaderWriter
{
    /// <summary>The packet header output.</summary>
    private readonly Span<byte> _destination;

    /// <summary>The number of bits available in the current byte.</summary>
    private int _available;

    /// <summary>The byte being assembled.</summary>
    private byte _current;

    /// <summary>The next output byte position.</summary>
    private int _offset;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000EncodePacketHeaderWriter"/> struct.</summary>
    /// <param name="destination">The header output span.</param>
    internal Jpeg2000EncodePacketHeaderWriter(Span<byte> destination)
    {
        _destination = destination;
        _available = Jpeg2000SamplePrecision.ByteBits;
    }

    /// <summary>Appends the specified number of binary digits.</summary>
    /// <param name="bits">The unsigned field value.</param>
    /// <param name="width">The number of digits, including zeros.</param>
    internal void Write(int bits, int width)
    {
        for (var index = width - 1; index >= 0; index--)
        {
            _available--;
            _current |= (byte)(((bits >> index) & 1) << _available);
            if (_available == 0)
            {
                Flush();
            }
        }
    }

    /// <summary>Emits final zero padding, including the stuffed zero after a final FF.</summary>
    /// <returns>The header length.</returns>
    internal int Finish()
    {
        if (_available != Jpeg2000SamplePrecision.ByteBits)
        {
            Flush();
        }

        return _offset;
    }

    /// <summary>Emits one byte and reserves the high bit after FF.</summary>
    private void Flush()
    {
        _destination[_offset] = _current;
        _offset++;
        _available = _current == byte.MaxValue ? Jpeg2000SamplePrecision.ByteBits - 1 : Jpeg2000SamplePrecision.ByteBits;
        _current = 0;
    }
}
