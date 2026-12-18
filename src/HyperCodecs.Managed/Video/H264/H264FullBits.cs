// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads bits from the payload of a slice, most significant bit first, in a form the slice decoder can keep between macroblocks.</summary>
[DebuggerDisplay("H264FullBits: bit {Position} of {_bitLength}")]
internal sealed class H264FullBits
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The most bits one call may read.</summary>
    private const int MaxRead = 32;

    /// <summary>The most leading zero bits an Exp-Golomb code may have.</summary>
    private const int MaxZeroRun = 32;

    /// <summary>The payload.</summary>
    private byte[] _data = [];

    /// <summary>The number of bits in the payload.</summary>
    private long _bitLength;

    /// <summary>The index of the rbsp stop bit, where the slice data ends.</summary>
    private long _stopBit;

    /// <summary>Gets or sets the index of the next bit to read.</summary>
    internal long Position { get; set; }

    /// <summary>Gets a value indicating whether more bits were read than the payload holds.</summary>
    internal bool IsOverrun => Position > _bitLength;

    /// <summary>Gets the payload.</summary>
    internal byte[] Data => _data;

    /// <summary>Gets the number of bytes in the payload.</summary>
    internal int ByteLength => (int)(_bitLength / ByteBits);

    /// <summary>Starts reading a payload.</summary>
    /// <param name="data">The payload, which must stay unchanged while it is read.</param>
    /// <param name="length">The number of bytes of the payload to read.</param>
    /// <param name="bitPosition">The index of the first bit to read.</param>
    internal void Start(byte[] data, int length, long bitPosition)
    {
        _data = data;
        _bitLength = (long)length * ByteBits;
        _stopBit = ExponentialGolomb.StopBit(data.AsSpan(0, length));
        Position = bitPosition;
    }

    /// <summary>Reads one bit.</summary>
    /// <returns>The bit, or 0 once the payload has run out.</returns>
    internal int ReadBit()
    {
        var position = Position++;
        return position >= _bitLength ? 0 : (_data[(int)(position >> 3)] >> (ByteBits - 1 - (int)(position & (ByteBits - 1)))) & 1;
    }

    /// <summary>Reads a number of bits as an unsigned number.</summary>
    /// <param name="count">The number of bits, from 0 to 32.</param>
    /// <returns>The value.</returns>
    internal uint ReadBits(int count)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxRead);
        uint value = 0;
        for (var index = 0; index < count; index++)
        {
            value = (value << 1) | (uint)ReadBit();
        }

        return value;
    }

    /// <summary>Reads an unsigned Exp-Golomb code, ue(v).</summary>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">The code is longer than a value can be.</exception>
    internal uint ReadUnsignedExponentialGolomb()
    {
        var zeros = 0;
        while (ReadBit() == 0)
        {
            zeros++;
            if (zeros >= MaxZeroRun || Position > _bitLength)
            {
                throw new InvalidDataException("An H.264 Exp-Golomb code is not valid.");
            }
        }

        return (uint)((1L << zeros) - 1 + ReadBits(zeros));
    }

    /// <summary>Reads a signed Exp-Golomb code, se(v).</summary>
    /// <returns>The value.</returns>
    internal int ReadSignedExponentialGolomb()
    {
        var code = ReadUnsignedExponentialGolomb();
        var magnitude = (int)((code + 1) >> 1);
        return (code & 1) != 0 ? magnitude : -magnitude;
    }

    /// <summary>Reads a truncated Exp-Golomb code, te(v).</summary>
    /// <param name="maximum">The largest value the element can have.</param>
    /// <returns>The value.</returns>
    internal int ReadTruncatedExponentialGolomb(int maximum) => maximum > 1 ? (int)ReadUnsignedExponentialGolomb() : 1 - ReadBit();

    /// <summary>Moves to the next byte boundary.</summary>
    internal void Align() => Position = (Position + ByteBits - 1) & ~(long)(ByteBits - 1);

    /// <summary>Checks whether the slice data holds more than the rbsp trailing bits.</summary>
    /// <returns>Whether more_rbsp_data() is true.</returns>
    internal bool MoreData() => Position < _stopBit;
}
