// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Run-length codes adaptive run length symbols and packs them with the stuffing of T.814 F.3 and F.4.</summary>
internal ref struct Jpeg2000HighThroughputAdaptiveRunLengthWriter
{
    /// <summary>The bits that fit in a byte following anything other than 0xFF.</summary>
    private const int FullByte = 8;

    /// <summary>The bits that fit in a byte following 0xFF.</summary>
    private const int StuffedByte = 7;

    /// <summary>The largest adaptive run length state index.</summary>
    private const int MaximumState = 12;

    /// <summary>The adaptive run length byte-stream.</summary>
    private readonly Span<byte> _target;

    /// <summary>The MEL_k state index.</summary>
    private int _state;

    /// <summary>The MEL_run count of zero symbols.</summary>
    private int _run;

    /// <summary>The MEL_t run threshold.</summary>
    private int _threshold;

    /// <summary>The partial byte, filled from its most significant bit.</summary>
    private int _pending;

    /// <summary>The number of free bits in the partial byte.</summary>
    private int _remaining;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000HighThroughputAdaptiveRunLengthWriter"/> struct.</summary>
    /// <param name="target">The output space.</param>
    internal Jpeg2000HighThroughputAdaptiveRunLengthWriter(Span<byte> target)
    {
        _target = target;
        _threshold = 1;
        _remaining = FullByte;
    }

    /// <summary>Gets the number of complete bytes.</summary>
    internal int Length { get; private set; }

    /// <summary>Gets the partial byte, left-aligned, for termination.</summary>
    internal readonly int Pending => (_pending << _remaining) & byte.MaxValue;

    /// <summary>Gets the mask of bits in <see cref="Pending"/> that belong to the adaptive run length stream.</summary>
    internal readonly int PendingMask => (byte.MaxValue << _remaining) & byte.MaxValue;

    /// <summary>Gets the MEL_E exponent table (T.814 Table 2).</summary>
    private static ReadOnlySpan<byte> Exponents => [0x00, 0x00, 0x00, 0x01, 0x01, 0x01, 0x02, 0x02, 0x02, 0x03, 0x03, 0x04, 0x05];

    /// <summary>Encodes one adaptive run length symbol (encodeMEL).</summary>
    /// <param name="symbol">Whether the symbol is one.</param>
    internal void Write(bool symbol)
    {
        if (!symbol)
        {
            _run++;
            if (_run >= _threshold)
            {
                WriteBit(1);
                _run = 0;
                _state = Math.Min(MaximumState, _state + 1);
                _threshold = 1 << Exponents[_state];
            }

            return;
        }

        WriteBit(0);
        for (var bit = Exponents[_state] - 1; bit >= 0; bit--)
        {
            WriteBit((_run >> bit) & 1);
        }

        _run = 0;
        _state = Math.Max(0, _state - 1);
        _threshold = 1 << Exponents[_state];
    }

    /// <summary>Flushes an unfinished run (termMEL).</summary>
    internal void Finish()
    {
        if (_run > 0)
        {
            WriteBit(1);
        }
    }

    /// <summary>Stores the terminating byte shared with the variable length code stream, or the adaptive run length byte alone.</summary>
    /// <param name="value">The byte to store.</param>
    internal void Append(int value)
    {
        _target[Length] = (byte)value;
        Length++;
    }

    /// <summary>Packs one bit, most significant first (emitMELBit).</summary>
    /// <param name="bit">The bit value.</param>
    private void WriteBit(int bit)
    {
        _pending = (_pending << 1) | bit;
        _remaining--;
        if (_remaining != 0)
        {
            return;
        }

        _target[Length] = (byte)_pending;
        Length++;
        _remaining = _pending == byte.MaxValue ? StuffedByte : FullByte;
        _pending = 0;
    }
}
