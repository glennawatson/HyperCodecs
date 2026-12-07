// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Packs bypass decisions in T.800 D.6 order, stuffing a zero after each FF byte.</summary>
/// <param name="target">The segment payload space without a dummy byte.</param>
internal ref struct Jpeg2000RawWriter(Span<byte> target) : IJpeg2000SymbolWriter
{
    /// <summary>The segment payload space.</summary>
    private readonly Span<byte> _target = target;

    /// <summary>The number of output bytes already completed.</summary>
    private int _written;

    /// <summary>The partially packed byte.</summary>
    private int _value;

    /// <summary>The number of unfilled bits, excluding a previously stuffed zero.</summary>
    private int _bits = Jpeg2000SamplePrecision.ByteBits;

    /// <inheritdoc/>
    readonly bool IJpeg2000SymbolWriter.IsRaw => true;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpeg2000SymbolWriter.Write(scoped ref byte context, int value)
    {
        _bits--;
        _value |= value << _bits;
        if (_bits == 0)
        {
            Emit();
        }
    }

    /// <summary>Pads a partial byte with alternating zero and one bits and avoids a trailing FF.</summary>
    /// <returns>The stuffed payload byte count.</returns>
    internal int Finish()
    {
        if (_bits == Jpeg2000SamplePrecision.ByteBits)
        {
            return _written;
        }

        const int Alternating = 0x55;
        var pad = Alternating >> (Jpeg2000SamplePrecision.ByteBits - _bits);
        _target[_written] = (byte)(_value | pad);
        return _written + 1;
    }

    /// <summary>Commits the current byte and accounts for stuffing in the next byte.</summary>
    private void Emit()
    {
        _target[_written] = (byte)_value;
        _written++;
        _bits = _value == byte.MaxValue ? Jpeg2000SamplePrecision.ByteBits - 1 : Jpeg2000SamplePrecision.ByteBits;
        _value = 0;
    }
}
