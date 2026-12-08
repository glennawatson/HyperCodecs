// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Encodes one terminated MQ codeword segment (T.800 C.2).</summary>
internal ref struct Jpeg2000MqWriter : IJpeg2000SymbolWriter
{
    /// <summary>The lowest normalized interval.</summary>
    private const uint Normalized = 0x8000;

    /// <summary>The position of the carry into the pending output byte.</summary>
    private const uint Carry = 0x08000000;

    /// <summary>The shift that selects the next ordinary output byte.</summary>
    private const int OrdinaryShift = 19;

    /// <summary>The shift that selects the seven usable bits following FF.</summary>
    private const int StuffedShift = OrdinaryShift + 1;

    /// <summary>The bit budget of the first byte before a possible carry (C.2.8).</summary>
    private const int InitialBits = 12;

    /// <summary>Allows for the pending byte and the decoder's lookahead when truncating an MQ segment.</summary>
    private const int PrefixLookahead = 3;

    /// <summary>Scratch storage including the dummy previous byte required by INITENC.</summary>
    private readonly Span<byte> _target;

    /// <summary>The position of the byte still subject to arithmetic carry.</summary>
    private int _pending;

    /// <summary>The remaining shift count before another byte becomes available.</summary>
    private int _bits;

    /// <summary>The arithmetic interval size.</summary>
    private uint _interval;

    /// <summary>The code register, including the carry bit.</summary>
    private uint _code;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000MqWriter"/> struct.</summary>
    /// <param name="target">Space for the block's complete codeword segment and its dummy preceding byte.</param>
    internal Jpeg2000MqWriter(Span<byte> target)
    {
        _target = target;
        _target[0] = 0;
        _interval = Normalized;
        _bits = InitialBits;
    }

    /// <inheritdoc/>
    readonly bool IJpeg2000SymbolWriter.IsRaw => false;

    /// <summary>Gets a sufficient prefix for this pass before a packet cut (T.800 D.4.3).</summary>
    internal readonly int PrefixLength => _pending + PrefixLookahead;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IJpeg2000SymbolWriter.Write(scoped ref byte context, int value) => Write(ref context, value);

    /// <summary>Encodes one decision and updates its context (T.800 C.2.4).</summary>
    /// <param name="context">The state number and most probable symbol.</param>
    /// <param name="value">The binary decision to encode.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Write(scoped ref byte context, int value)
    {
        var state = context >> 1;
        var moreProbableSymbol = context & 1;
        uint probabilityEstimate = Jpeg2000Mq.Probability[state];
        _interval -= probabilityEstimate;
        if (value != moreProbableSymbol)
        {
            if (_interval < probabilityEstimate)
            {
                _code += probabilityEstimate;
            }
            else
            {
                _interval = probabilityEstimate;
            }

            context = (byte)(Jpeg2000Mq.LessProbableSymbolStates[state] ^ moreProbableSymbol);
            Normalize();
            return;
        }

        if (_interval >= Normalized)
        {
            _code += probabilityEstimate;
            return;
        }

        if (_interval < probabilityEstimate)
        {
            _interval = probabilityEstimate;
        }
        else
        {
            _code += probabilityEstimate;
        }

        context = (byte)(Jpeg2000Mq.MoreProbableSymbolStates[state] ^ moreProbableSymbol);
        Normalize();
    }

    /// <summary>Terminates the codeword and returns the bytes after the dummy byte (T.800 C.2.9).</summary>
    /// <returns>The arithmetic codeword without an FF terminator.</returns>
    internal ReadOnlySpan<byte> Finish()
    {
        var limit = _code + _interval;
        _code |= ushort.MaxValue;
        if (_code >= limit)
        {
            _code -= Normalized;
        }

        _code <<= _bits;
        EmitByte();
        _code <<= _bits;
        EmitByte();
        var end = _target[_pending] == byte.MaxValue ? _pending : _pending + 1;
        return _target[1..end];
    }

    /// <summary>Terminates an MQ segment with the prescribed checkable suffix (T.800 D.4.2).</summary>
    /// <returns>The payload byte count, excluding the dummy and pending bytes.</returns>
    internal int FinishPredictably()
    {
        for (var remaining = InitialBits - _bits; remaining > 0; remaining -= _bits)
        {
            _code <<= _bits;
            EmitByte();
        }

        if (_target[_pending] != byte.MaxValue)
        {
            EmitByte();
        }

        return _pending - 1;
    }

    /// <summary>Restores the normalized interval and emits bytes as their bits become available (T.800 C.2.6).</summary>
    private void Normalize()
    {
        do
        {
            _interval <<= 1;
            _code <<= 1;
            _bits--;
            if (_bits == 0)
            {
                EmitByte();
            }
        }
        while (_interval < Normalized);
    }

    /// <summary>Applies the carry to the pending byte and stuffs a zero after FF (T.800 C.2.7).</summary>
    private void EmitByte()
    {
        ref var preceding = ref _target[_pending];
        if (preceding != byte.MaxValue && _code >= Carry)
        {
            preceding++;
            _code &= Carry - 1;
        }

        var stuffed = preceding == byte.MaxValue;
        var shift = stuffed ? StuffedShift : OrdinaryShift;
        _pending++;
        _target[_pending] = (byte)(_code >> shift);
        _code &= (1U << shift) - 1;
        _bits = stuffed ? Jpeg2000SamplePrecision.ByteBits - 1 : Jpeg2000SamplePrecision.ByteBits;
    }
}
