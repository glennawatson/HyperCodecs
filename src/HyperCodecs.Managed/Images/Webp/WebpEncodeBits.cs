// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Webp;

/// <summary>Counts or writes least-significant-bit-first fields without buffering the encoded image.</summary>
internal ref struct WebpEncodeBits
{
    /// <summary>The smallest output window requested from the destination.</summary>
    private const int WindowBytes = 512;

    /// <summary>The bit width of an emitted word.</summary>
    private const int WordBits = 32;

    /// <summary>The bit width of a final partial byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The destination window.</summary>
    private readonly WebpEncodeOutput _destination;

    /// <summary>Whether to count without writing.</summary>
    private readonly bool _measure;

    /// <summary>The destination's current writable window.</summary>
    private Span<byte> _window;

    /// <summary>The number of whole output bytes held in the window.</summary>
    private int _position;

    /// <summary>The next bits to write, with their earliest bit at the bottom.</summary>
    private ulong _pending;

    /// <summary>The number of bits still pending before a whole word can be written.</summary>
    private int _bitCount;

    /// <summary>Initializes a new instance of the <see cref="WebpEncodeBits"/> struct.</summary>
    /// <param name="destination">The output window, or default to measure without writing.</param>
    internal WebpEncodeBits(WebpEncodeOutput destination)
    {
        _destination = destination;
        _measure = destination.IsMeasuring;
    }

    /// <summary>Gets the exact bit count when measuring a prefix.</summary>
    internal int MeasuredBits { get; private set; }

    /// <summary>Appends a field of at most 31 bits in on-wire order.</summary>
    /// <param name="value">The field value, with high unused bits zero.</param>
    /// <param name="count">The field width.</param>
    internal void Write(uint value, int count)
    {
        if (_measure)
        {
            MeasuredBits += count;
            return;
        }

        _pending |= (ulong)value << _bitCount;
        _bitCount += count;
        if (_bitCount < WordBits)
        {
            return;
        }

        EnsureSpace(sizeof(uint), WindowBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(_window[_position..], (uint)_pending);
        _position += sizeof(uint);
        _pending >>= WordBits;
        _bitCount -= WordBits;
    }

    /// <summary>Writes the last bits with zero byte padding, then advances the destination.</summary>
    internal void Finish()
    {
        if (_measure)
        {
            return;
        }

        if (_bitCount != 0)
        {
            var bytes = (_bitCount + ByteBits - 1) / ByteBits;
            EnsureSpace(bytes, bytes);
            while (_bitCount > 0)
            {
                _window[_position] = (byte)_pending;
                _position++;
                _pending >>= ByteBits;
                _bitCount -= ByteBits;
            }
        }

        if (_position != 0)
        {
            _destination.Advance(_position);
        }

        _window = default;
        _position = 0;
    }

    /// <summary>Advances the current window before requesting space for another word.</summary>
    /// <param name="required">The number of bytes about to be written.</param>
    /// <param name="preferred">The number of bytes to reserve when acquiring a new window.</param>
    private void EnsureSpace(int required, int preferred)
    {
        if (_window.Length - _position >= required)
        {
            return;
        }

        if (_position != 0)
        {
            _destination.Advance(_position);
        }

        _window = _destination.GetSpan(preferred);
        _position = 0;
    }
}
