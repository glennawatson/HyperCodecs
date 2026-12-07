// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;

namespace HyperCodecs.Tests;

/// <summary>Writes synthetic T.800 packet headers, retaining the block's Lblock between layers.</summary>
internal sealed class Jpeg2000PacketHeaderWriter
{
    /// <summary>The width of a packed byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The complete packet header bytes.</summary>
    private readonly ArrayBufferWriter<byte> _bytes = new();

    /// <summary>The byte in progress.</summary>
    private byte _current;

    /// <summary>The number of bits still available in the byte.</summary>
    private int _available = ByteBits;

    /// <summary>Writes a fixed-width value from most significant bit to least significant.</summary>
    /// <param name="value">The bits to append.</param>
    /// <param name="width">The field width, including leading zeroes.</param>
    internal void Write(int value, int width)
    {
        for (var bit = width - 1; bit >= 0; bit--)
        {
            _available--;
            _current |= (byte)(((value >> bit) & 1) << _available);
            if (_available == 0)
            {
                Flush();
            }
        }
    }

    /// <summary>Writes the number of added passes and their byte length (T.800 Table B.4 and B.10.7.1).</summary>
    /// <param name="passes">The passes contributed by the current packet.</param>
    /// <param name="length">The number of contributed bytes.</param>
    /// <param name="lengthBits">The Lblock value to carry into the next layer.</param>
    internal void WriteContribution(int passes, int length, ref int lengthBits)
    {
        WritePassCount(passes);
        var passBits = BitOperations.Log2((uint)passes);
        var width = Math.Max(lengthBits + passBits, BitOperations.Log2((uint)length) + 1);
        for (var extra = lengthBits + passBits; extra < width; extra++)
        {
            Write(1, 1);
        }

        Write(0, 1);
        Write(length, width);
        lengthBits = width - passBits;
    }

    /// <summary>Pads the final byte or emits the zero bit required after FF.</summary>
    /// <returns>The packed header.</returns>
    internal ReadOnlySpan<byte> Complete()
    {
        if (_available != ByteBits)
        {
            Flush();
        }

        return _bytes.WrittenSpan;
    }

    /// <summary>Writes the pass-count codeword from Table B.4.</summary>
    /// <param name="passes">The number of consecutive coding passes.</param>
    private void WritePassCount(int passes)
    {
        const int TwoPasses = 2;
        const int FirstShort = 3;
        const int FirstMedium = 6;
        const int FirstLong = 37;
        const int ShortWidth = 4;
        const int MediumWidth = 5;
        const int LongWidth = 7;
        switch (passes)
        {
            case 1:
            {
                Write(0, 1);
                break;
            }

            case TwoPasses:
            {
                Write(0x02, TwoPasses);
                break;
            }

            case < FirstMedium:
            {
                Write(0x0C + passes - FirstShort, ShortWidth);
                break;
            }

            default:
            {
                Write(0x0F, ShortWidth);
                Write(Math.Min(0x1F, passes - FirstMedium), MediumWidth);
                if (passes >= FirstLong)
                {
                    Write(passes - FirstLong, LongWidth);
                }

                break;
            }
        }
    }

    /// <summary>Emits the pending byte and reserves the high bit after FF (T.800 B.10.1).</summary>
    private void Flush()
    {
        _bytes.GetSpan(1)[0] = _current;
        _bytes.Advance(1);
        _available = _current == byte.MaxValue ? ByteBits - 1 : ByteBits;
        _current = 0;
    }
}
