// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Writes the binary MQ arithmetic code defined by T.88 Annex E.</summary>
internal ref struct ArithmeticEncoder
{
    /// <summary>The number of shifts before the initial code byte.</summary>
    private const int InitialBits = 12;

    /// <summary>The shift that selects an ordinary output byte.</summary>
    private const int ByteShift = 19;

    /// <summary>The number of bits in an unstuffed byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The position of a carry into the preceding byte.</summary>
    private const uint Carry = 0x08000000;

    /// <summary>The second byte of the terminating marker.</summary>
    private const byte EndMarker = 0xAC;

    /// <summary>The storage owned by the region encoder.</summary>
    private readonly ref FaxPayloadStorage _payload;

    /// <summary>The bytes to commit to the payload as a batch.</summary>
    private readonly Span<byte> _staging;

    /// <summary>The number of complete bytes in staging.</summary>
    private int _written;

    /// <summary>The byte still subject to arithmetic carry, or -1 before the first byte.</summary>
    private int _pending = -1;

    /// <summary>The current arithmetic interval.</summary>
    private uint _interval = ArithmeticProbability.NormalInterval;

    /// <summary>The accumulated arithmetic code, including the carry bit.</summary>
    private uint _code;

    /// <summary>The shifts remaining before releasing another byte.</summary>
    private int _bits = InitialBits;

    /// <summary>Initializes a new instance of the <see cref="ArithmeticEncoder"/> struct.</summary>
    /// <param name="payload">The caller-owned region payload buffer.</param>
    /// <param name="staging">Nonempty scratch storage for complete output bytes.</param>
    internal ArithmeticEncoder(ref FaxPayloadStorage payload, Span<byte> staging)
    {
        _payload = ref payload;
        _staging = staging;
    }

    /// <summary>Gets the number of bytes already fixed, including staged bytes but not the pending byte.</summary>
    internal readonly int WrittenLength => _payload.WrittenSpan.Length + _written;

    /// <summary>Encodes one context-dependent decision and updates the probability state.</summary>
    /// <param name="context">The packed probability state and more likely value.</param>
    /// <param name="value">The decision, 0 or 1.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void WriteBit(ref byte context, int value)
    {
        var state = context & ArithmeticProbability.StateMask;
        var sense = context & ArithmeticProbability.SenseBit;
        uint probability = ArithmeticProbability.Intervals[state];
        _interval -= probability;
        var moreLikely = (value == 0) == (sense == 0);
        if (moreLikely && _interval >= ArithmeticProbability.NormalInterval)
        {
            _code += probability;
            return;
        }

        // The lower subinterval is the less likely symbol unless the widths require an exchange.
        if (moreLikely == (_interval < probability))
        {
            _interval = probability;
        }
        else
        {
            _code += probability;
        }

        var next = moreLikely ? ArithmeticProbability.MoreLikelyStates[state] : ArithmeticProbability.LessLikelyStates[state];
        context = (byte)(next ^ sense);
        Normalize();
    }

    /// <summary>Finishes the codeword and appends its marker, as specified by T.88 E.2.9.</summary>
    internal void Finish()
    {
        var limit = _code + _interval;
        _code |= ushort.MaxValue;
        if (_code >= limit)
        {
            _code -= ArithmeticProbability.NormalInterval;
        }

        _code <<= _bits;
        EmitByte();
        _code <<= _bits;
        EmitByte();
        if (_pending != byte.MaxValue)
        {
            Stage((byte)_pending);
        }

        Stage(byte.MaxValue);
        Stage(EndMarker);
        Drain();
    }

    /// <summary>Renormalizes the interval, shifting directly to each byte boundary.</summary>
    private void Normalize()
    {
        const int NormalLeadingZeros = 16;
        var shifts = BitOperations.LeadingZeroCount(_interval) - NormalLeadingZeros;
        _interval <<= shifts;
        while (shifts >= _bits)
        {
            _code <<= _bits;
            shifts -= _bits;
            EmitByte();
        }

        _code <<= shifts;
        _bits -= shifts;
    }

    /// <summary>Resolves carry and releases a complete byte before taking the next byte from the code register.</summary>
    private void EmitByte()
    {
        if (_pending >= 0)
        {
            if (_pending != byte.MaxValue && _code >= Carry)
            {
                _pending++;
                _code &= Carry - 1;
            }

            Stage((byte)_pending);
        }

        var stuffed = _pending == byte.MaxValue;
        var shift = stuffed ? ByteShift + 1 : ByteShift;
        _pending = (byte)(_code >> shift);
        _code &= (1U << shift) - 1;
        _bits = stuffed ? ByteBits - 1 : ByteBits;
    }

    /// <summary>Appends a finalized byte to the staging span.</summary>
    /// <param name="value">A byte no longer subject to carry.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Stage(byte value)
    {
        _staging[_written] = value;
        _written++;
        if (_written == _staging.Length)
        {
            Drain();
        }
    }

    /// <summary>Moves all complete staged bytes to the region payload.</summary>
    private void Drain()
    {
        _staging[.._written].CopyTo(_payload.GetSpan(_written));
        _payload.Advance(_written);
        _written = 0;
    }
}
