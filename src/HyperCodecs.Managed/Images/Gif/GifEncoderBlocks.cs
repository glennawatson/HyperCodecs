// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Gif;

/// <summary>Packs LZW codes least-significant bit first into GIF image data sub-blocks.</summary>
/// <param name="destination">Receives complete GIF data sub-blocks.</param>
internal ref struct GifEncoderBlocks(IBufferWriter<byte> destination)
{
    /// <summary>The largest sub-block payload specified by GIF.</summary>
    private const int PayloadLimit = byte.MaxValue;

    /// <summary>The number of bits forming an output byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The caller's current block, including its length byte.</summary>
    private Span<byte> _block;

    /// <summary>The number of payload bytes written into the current block.</summary>
    private int _length;

    /// <summary>The pending bits at the low end of the accumulator.</summary>
    private uint _pending;

    /// <summary>The number of pending bits.</summary>
    private int _bitCount;

    /// <summary>Appends a code at the current code width.</summary>
    /// <param name="code">The LZW code.</param>
    /// <param name="width">The number of bits in the code.</param>
    internal void Write(int code, int width)
    {
        _pending |= (uint)code << _bitCount;
        _bitCount += width;
        while (_bitCount >= ByteBits)
        {
            WriteByte((byte)_pending);
            _pending >>= ByteBits;
            _bitCount -= ByteBits;
        }
    }

    /// <summary>Zero-pads the last byte and closes the image data sub-blocks.</summary>
    internal void Finish()
    {
        if (_bitCount != 0)
        {
            WriteByte((byte)_pending);
        }

        if (_length != 0)
        {
            Flush();
        }

        destination.Write<byte>([0]);
    }

    /// <summary>Writes a byte into the current block, committing it when full.</summary>
    /// <param name="value">The next packed byte.</param>
    private void WriteByte(byte value)
    {
        if (_length == 0)
        {
            _block = destination.GetSpan(PayloadLimit + 1);
        }

        _length++;
        _block[_length] = value;
        if (_length == PayloadLimit)
        {
            Flush();
        }
    }

    /// <summary>Commits the length and payload of the current block.</summary>
    private void Flush()
    {
        _block[0] = (byte)_length;
        destination.Advance(_length + 1);
        _block = default;
        _length = 0;
    }
}
