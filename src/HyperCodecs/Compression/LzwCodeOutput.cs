// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression;

/// <summary>Writes or sizes a byte-aligned, high-bit-first LZW code stream.</summary>
/// <param name="destination">The output bytes, or an empty span for sizing only.</param>
internal ref struct LzwCodeOutput(Span<byte> destination)
{
    /// <summary>The output span.</summary>
    private Span<byte> _destination = destination;

    /// <summary>The low bits awaiting output.</summary>
    private uint _bits;

    /// <summary>The number of pending bits.</summary>
    private int _pending;

    /// <summary>The number of bytes already written or counted.</summary>
    private long _length;

    /// <summary>Gets the complete bytes written into the active output span.</summary>
    internal readonly int BytesWritten => checked((int)_length);

    /// <summary>Continues the code stream in a fresh span without flushing pending bits.</summary>
    /// <param name="output">The next writable span.</param>
    internal void ContinueIn(Span<byte> output)
    {
        _destination = output;
        _length = 0;
    }

    /// <summary>Appends a code using the supplied width.</summary>
    /// <param name="code">The next data or control code.</param>
    /// <param name="width">The number of active code bits.</param>
    internal void Write(int code, int width)
    {
        _bits = (_bits << width) | (uint)code;
        _pending += width;
        while (_pending >= LzwCode.ByteBits)
        {
            _pending -= LzwCode.ByteBits;
            WriteByte((byte)(_bits >> _pending));
        }
    }

    /// <summary>Flushes the last byte with zero padding to the right.</summary>
    /// <returns>The number of encoded bytes.</returns>
    internal int Finish()
    {
        if (_pending != 0)
        {
            WriteByte((byte)(_bits << (LzwCode.ByteBits - _pending)));
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(_length, (long)Array.MaxLength);
        return (int)_length;
    }

    /// <summary>Emits or counts a complete byte.</summary>
    /// <param name="value">The next byte of the LZW stream.</param>
    private void WriteByte(byte value)
    {
        if (!_destination.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(_length, (long)_destination.Length, nameof(destination));
            _destination[(int)_length] = value;
        }

        _length++;
    }
}
